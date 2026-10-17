using System.Text.Json;
using RabbitMQ.Client;
// AsyncEventingBasicConsumer ve BasicDeliverEventArgs.
using RabbitMQ.Client.Events;
// BrokerUnreachableException.
using RabbitMQ.Client.Exceptions;

namespace YgzBank.Compliance.Worker.Kyc;

// -----------------------------------------------------------------------------
// KycCheckConsumer: compliance.kyc-check kuyruğunu dinleyen arka plan işi. (1.1)
//
// BackgroundService: uygulama açıkken arka planda sürekli çalışan iş. Host,
// açılışta ExecuteAsync'i çağırır; kapanışta stoppingToken'ı iptal eder.
//
// Üç temel kavram:
//   - Manuel onay (ack): Mesajı ALDIĞIMIZDA değil, İŞİMİZ BİTTİĞİNDE
//     RabbitMQ'ya "tamam, silebilirsin" deriz (BasicAck). İşlerken çökersek
//     onay gitmez; RabbitMQ mesajı başka bir işçiye (ya da yeniden açılınca
//     bize) tekrar verir. Mesaj kaybolmaz.
//   - Prefetch: Bir işçiye aynı anda en fazla kaç onaylanmamış mesaj
//     verileceği. 1 seçtik: her işçi bir işi bitirmeden yenisini almaz.
//     Böylece iki işçi varsa işler aralarında ADİL dağılır; biri boşta
//     beklerken öteki önünde biriken 100 mesajla uğraşmaz.
//   - En az bir kez teslim (at-least-once): Onayı gönderemeden çökersek iş
//     yapılmış olsa bile mesaj TEKRAR gelir. Bu yüzden işlem tekrar çalışınca
//     zarar vermemeli (idempotent). KYC sorgusu yalnız okuma yaptığı için
//     tekrarı zararsız; sonucu kaydetmeye başladığımızda (1.2) buna dikkat edeceğiz.
// -----------------------------------------------------------------------------
public sealed class KycCheckConsumer(
    IConfiguration configuration,
    IHostEnvironment environment,
    KycVerifier verifier,
    ILogger<KycCheckConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = configuration["RabbitMq:Host"] ?? "rabbitmq",
            VirtualHost = configuration["RabbitMq:VirtualHost"] ?? "ygzbank",
            UserName = configuration["RabbitMq:User"]
                ?? throw MissingSetting("RabbitMq:User"),
            Password = configuration["RabbitMq:Password"]
                ?? throw MissingSetting("RabbitMq:Password"),
            // Yönetim arayüzünde hangi işçinin hangi bağlantı olduğu görünsün.
            // Birden çok kopya çalışınca (ölçekleme) container adları farklı olur.
            ClientProvidedName = $"compliance-worker-{Environment.MachineName}",
            // Bağlantı koparsa istemci kendisi yeniden bağlanır ve tüketiciyi
            // (consumer) yeniden kaydeder. RabbitMQ yeniden başlasa da işçi
            // elle müdahale gerekmeden işine devam eder.
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(5),
        };

        // İlk bağlantı: RabbitMQ henüz hazır değilse birkaç saniyede bir tekrar dene.
        // (Otomatik kurtarma yalnız KURULMUŞ bir bağlantı koparsa devreye girer.)
        await using var connection = await ConnectWithRetryAsync(factory, stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        // Sonucu Onboarding'e göndermek için AYRI bir kanal (1.3). Okuma ve
        // yazmayı aynı kanalda yapmak önerilmez: biri yavaşlarsa öteki de
        // bekler. Bu kanal publisher confirm açık: RabbitMQ "aldım" demeden
        // gönderim tamamlanmaz.
        await using var resultChannel = await connection.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true),
            stoppingToken);

        // Prefetch = 1 (yukarıdaki açıklama). prefetchSize 0 = bayt sınırı yok;
        // global false = sınır bu tüketiciye özel.
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, stoppingToken);

        // Kuyruktan mesaj geldikçe ReceivedAsync olayı tetiklenir.
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) => HandleAsync(channel, resultChannel, delivery, stoppingToken);

        // Kuyruğu dinlemeye başla. autoAck: false = onayı biz, iş bitince göndereceğiz.
        await channel.BasicConsumeAsync(
            KycCheckRequested.Queue, autoAck: false, consumer: consumer, cancellationToken: stoppingToken);

        logger.LogInformation("Kuyruk dinleniyor: {Queue}", KycCheckRequested.Queue);

        // Servis kapanana kadar bekle. Mesajlar arka planda ReceivedAsync ile işleniyor.
        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Normal kapanış: stoppingToken iptal edildi.
        }
    }

    // Tek bir mesajın işlenmesi.
    private async Task HandleAsync(
        IChannel channel, IChannel resultChannel, BasicDeliverEventArgs delivery, CancellationToken stoppingToken)
    {
        // DeliveryTag: bu kanaldaki teslimatın sıra numarası. Onay (ack) bununla verilir.
        var tag = delivery.DeliveryTag;
        var messageId = delivery.BasicProperties.MessageId;

        // 1) Beklediğimiz tipte mi? Değilse işleyemeyiz.
        KycCheckRequested? request = null;
        if (delivery.BasicProperties.Type == KycCheckRequested.MessageType)
        {
            try
            {
                request = JsonSerializer.Deserialize<KycCheckRequested>(delivery.Body.Span, JsonSerializerOptions.Web);
            }
            catch (JsonException)
            {
                // Bozuk JSON: aşağıda reddedilecek.
            }
        }

        if (request is null)
        {
            // "Zehirli mesaj" (poison message): kaç kez denenirse denensin
            // işlenemez. Kuyruğa geri koysaydık sonsuza dek dönüp dururdu.
            // requeue: false -> kuyruktan çıkar. ŞU AN bu mesaj kaybolur;
            // 1.4'te bunun yerine bir "dead-letter" kuyruğuna gidecek.
            logger.LogError(
                "İşlenemeyen mesaj reddedildi. MessageId={MessageId} Type={Type}",
                messageId, delivery.BasicProperties.Type);
            await channel.BasicNackAsync(tag, multiple: false, requeue: false);
            return;
        }

        try
        {
            // Redelivered: true ise bu mesaj daha önce birine verilmiş ama
            // onaylanmamış (ör. işçi işlerken çöktü). Tekrar teslimi logda görelim.
            logger.LogInformation(
                "KYC başladı. ApplicationId={ApplicationId} MessageId={MessageId} TekrarTeslim={Redelivered}",
                request.ApplicationId, messageId, delivery.Redelivered);

            // 2) Asıl iş: (taklit) nüfus sorgusu. 1,5-3 sn sürer.
            var outcome = await verifier.VerifyAsync(request, stoppingToken);

            // 3) Sonucu Onboarding'e geri bildir (1.3).
            //
            //    SIRA ÖNEMLİ: önce sonucu gönder, SONRA komutu onayla (ack).
            //    - Sonuç gitmeden çökersek: komut onaylanmamıştır, kuyruğa geri
            //      döner, KYC tekrar yapılır, sonuç yine gönderilir. Kayıp yok.
            //    - Sonuç gittikten sonra, onaydan önce çökersek: komut geri döner,
            //      sonuç İKİNCİ kez gönderilir. Bu yüzden Onboarding aynı sonucu
            //      iki kez almaya hazır olmalı (idempotent alıcı).
            //    Compliance'ın veritabanı yok, outbox kullanamaz. Gerek de yok:
            //    gelen komut, onaylanana kadar kuyrukta durduğu için zaten bir
            //    "giden kutusu" gibi davranıyor.
            await PublishResultAsync(resultChannel, request, outcome, messageId, stoppingToken);

            // 4) Logla. TCKN ve ad YOK; yalnız başvuru kimliği ve sonuç.
            logger.LogInformation(
                "KYC tamamlandı, sonuç gönderildi. ApplicationId={ApplicationId} Sonuc={Outcome}",
                request.ApplicationId, outcome);

            // 5) İş bitti: komutu onayla. RabbitMQ komutu ancak şimdi kuyruktan siler.
            await channel.BasicAckAsync(tag, multiple: false);
        }
        catch (Exception ex)
        {
            // Beklenmeyen hata ya da servis kapanıyor (stoppingToken iptal).
            // requeue: true -> mesajı kuyruğa geri koy; tekrar denensin.
            // Quorum kuyruk, aynı mesaj çok kez (varsayılan 20) başarısız olursa
            // onu sonsuza dek döndürmez. 1.4'te bu sınırı dead-letter ile ele alacağız.
            logger.LogWarning(
                "KYC yarıda kaldı, mesaj kuyruğa geri kondu. ApplicationId={ApplicationId} Neden={Reason}",
                request.ApplicationId, ex.GetType().Name);

            // Kanal kapanıyorsa nack gönderilemez; sorun değil: onaylanmamış
            // mesajlar bağlantı kapanınca RabbitMQ tarafından zaten geri konur.
            if (channel.IsOpen)
            {
                await channel.BasicNackAsync(tag, multiple: false, requeue: true);
            }
        }
    }

    // KYC sonucunu ygzbank.onboarding exchange'ine bırakır ve onayı bekler. (1.3)
    private static async Task PublishResultAsync(
        IChannel resultChannel, KycCheckRequested request, KycOutcome outcome, string? commandMessageId,
        CancellationToken stoppingToken)
    {
        var result = new KycCompleted(request.ApplicationId, outcome.ToString(), DateTimeOffset.UtcNow);

        var properties = new BasicProperties
        {
            // DETERMİNİSTİK mesaj kimliği: sonucun kimliği, onu doğuran komutun
            // kimliğinden türetiliyor. Aynı komut iki kez işlenirse (çökme sonrası
            // tekrar teslim) iki sonuç mesajının kimliği de AYNI olur; alıcı ikinci
            // mesajın bir tekrar olduğunu bu kimlikten anlayabilir.
            // Her seferinde Guid.NewGuid() kullansaydık, tekrarlar birbirinden
            // farklı mesajlar gibi görünürdü.
            MessageId = $"kyc-result:{commandMessageId}",
            Type = KycCompleted.MessageType,
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
        };

        // mandatory: hiçbir kuyruğa gidemezse sessizce kaybolmasın, hata dönsün.
        // Kanal publisher confirm açık: RabbitMQ onaylamadan bu satır bitmez.
        await resultChannel.BasicPublishAsync(
            KycCompleted.Exchange, KycCompleted.RoutingKey, mandatory: true,
            basicProperties: properties,
            body: JsonSerializer.SerializeToUtf8Bytes(result, JsonSerializerOptions.Web),
            cancellationToken: stoppingToken);
    }

    // Eksik ayar hatası. Mesaj, sorunu bulmayı kolaylaştırmak için hangi
    // ortamda çalışıldığını ve ayarın nereden gelmesi gerektiğini de söylüyor.
    // (VS Code ile debug sırasında eklendi: "yapılandırılmamış" tek başına,
    // sorunun eksik parola mı yoksa yanlış ortam mı olduğunu söylemiyordu.)
    private InvalidOperationException MissingSetting(string key) => new(
        $"{key} yapılandırılmamış (ortam: {environment.EnvironmentName}). " +
        "Docker'da: .env ve docker-compose.yml. " +
        "Yerelde: ortam Development olmalı (user secrets yalnız orada okunur) ve scripts/dev-secrets.ps1 çalıştırılmış olmalı. " +
        // Teşhis: hangi ayar kaynakları yüklü? (Yalnız kaynak adları; değer yok.)
        $"Yüklü ayar kaynakları: {DescribeProviders(configuration)}");

    // Ayar kaynaklarının adlarını listeler, ör. "JsonConfigurationProvider for
    // 'secrets.json' (Optional)". Değerleri DEĞİL, yalnız kaynakları gösterir.
    private static string DescribeProviders(IConfiguration configuration) =>
        configuration is IConfigurationRoot root
            ? string.Join(" | ", root.Providers.Select(p => p.ToString()))
            : "(bilinmiyor)";

    // RabbitMQ'ya bağlanana kadar 3 saniyede bir dene.
    private async Task<IConnection> ConnectWithRetryAsync(ConnectionFactory factory, CancellationToken stoppingToken)
    {
        while (true)
        {
            try
            {
                return await factory.CreateConnectionAsync(stoppingToken);
            }
            catch (BrokerUnreachableException)
            {
                logger.LogWarning("RabbitMQ'ya bağlanılamadı, 3 sn sonra tekrar denenecek.");
                await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
            }
        }
    }
}
