using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;
using YgzBank.Onboarding.Api.Applications;

namespace YgzBank.Onboarding.Api.Messaging;

// -----------------------------------------------------------------------------
// KycResultConsumer: Compliance'tan gelen KYC sonuçlarını alan görevli. (1.3)
//
// Sade hâli: Başvuru masasının ikinci görevlisi. Kontrol odasından gelen
// "şu başvurunun sonucu: geçti / geçmedi" notlarını alır, dolaptaki başvurunun
// durumunu günceller ve "tamam" der.
//
// EN ÖNEMLİ KURAL: Aynı not İKİ KEZ gelebilir. (Compliance sonucu gönderip
// komutu onaylayamadan çökerse, komut tekrar işlenir ve sonuç tekrar gelir.)
// İkinci not hiçbir şeyi bozmamalı: alıcı IDEMPOTENT olmalı.
//
// Bunu iki şey sağlıyor:
//   1) Durum kuralı: Yalnız "Submitted" bir başvuru güncellenir. Sonuç bir kez
//      uygulanınca başvuru artık Submitted değildir; ikinci not hiçbir satırı
//      değiştirmez (EfApplicationStore.ApplyKycResultAsync).
//   2) Bu kural veritabanında, tek bir koşullu UPDATE ile kontrol ediliyor;
//      iki not aynı anda gelse bile yalnız biri uygular.
//
// Not: Böyle doğal bir durum kuralı olmayan işlerde genel çözüm "inbox"
// tablosudur: işlenen her mesajın kimliği (MessageId) iş verisiyle aynı
// transaction'da kaydedilir, aynı kimlik ikinci kez gelirse atlanır. Burada
// durum kuralı yettiği için ayrı bir tablo eklemedik.
// -----------------------------------------------------------------------------
public sealed class KycResultConsumer(
    IConfiguration configuration,
    IServiceScopeFactory scopeFactory,
    ILogger<KycResultConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Gönderenden (RabbitMqPublisher) AYRI bir bağlantı.
        var factory = RabbitMqConnectionFactory.Create(configuration, "onboarding-kyc-result-consumer");

        await using var connection = await ConnectWithRetryAsync(factory, stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        // Aynı anda birkaç sonucu işleyebiliriz (her biri kısa bir UPDATE).
        // 10: işçi bir sonucu işlerken sıradaki 9'u elinde hazır tutar.
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 10, global: false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) => HandleAsync(channel, delivery, stoppingToken);

        // autoAck: false -> onayı iş bitince biz veriyoruz.
        await channel.BasicConsumeAsync(KycCompleted.Queue, autoAck: false, consumer: consumer, cancellationToken: stoppingToken);
        logger.LogInformation("Kuyruk dinleniyor: {Queue}", KycCompleted.Queue);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Normal kapanış.
        }
    }

    private async Task HandleAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken stoppingToken)
    {
        var tag = delivery.DeliveryTag;
        var messageId = delivery.BasicProperties.MessageId;

        // 1) Mesajı oku ve sonucu başvuru durumuna çevir.
        KycCompleted? result = null;
        if (delivery.BasicProperties.Type == KycCompleted.MessageType)
        {
            try
            {
                result = JsonSerializer.Deserialize<KycCompleted>(delivery.Body.Span, JsonSerializerOptions.Web);
            }
            catch (JsonException)
            {
                // Bozuk JSON: aşağıda reddedilecek.
            }
        }

        var newStatus = result?.Outcome switch
        {
            "Passed" => ApplicationStatuses.KycPassed,
            "Rejected" => ApplicationStatuses.KycRejected,
            _ => null,
        };

        if (result is null || newStatus is null)
        {
            // İşlenemez mesaj: tekrar denemek sonucu değiştirmez. Kuyruktan
            // çıkar (1.4'te dead-letter kuyruğuna gidecek).
            logger.LogError(
                "İşlenemeyen KYC sonucu reddedildi. MessageId={MessageId} Type={Type}",
                messageId, delivery.BasicProperties.Type);
            await channel.BasicNackAsync(tag, multiple: false, requeue: false);
            return;
        }

        try
        {
            // 2) Bu mesaj için bir scope ve DbContext aç (görevli uzun yaşar,
            //    DbContext Scoped; OutboxRelay ile aynı neden).
            await using var scope = scopeFactory.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<IApplicationStore>();

            // 3) Koşullu güncelleme: yalnız Submitted ise.
            var outcome = await store.ApplyKycResultAsync(result.ApplicationId, newStatus, stoppingToken);

            switch (outcome)
            {
                case KycResultApplication.Applied:
                    logger.LogInformation(
                        "KYC sonucu uygulandı. ApplicationId={ApplicationId} YeniDurum={Status} MessageId={MessageId}",
                        result.ApplicationId, newStatus, messageId);
                    break;

                case KycResultApplication.AlreadyApplied:
                    // Tekrar gelen not. Hata DEĞİL: beklenen bir durum. Görmezden
                    // gel ve onayla; yoksa sonsuza dek tekrar gelir.
                    logger.LogInformation(
                        "KYC sonucu zaten uygulanmış, tekrar gelen mesaj yok sayıldı. ApplicationId={ApplicationId} MessageId={MessageId}",
                        result.ApplicationId, messageId);
                    break;

                case KycResultApplication.NotFound:
                    // Olmaması gereken durum: outbox sayesinde komut ancak başvuru
                    // kaydedildiyse gider. Yine de olursa mesajı tekrar denemek
                    // bir şey değiştirmez; hata olarak logla.
                    logger.LogError(
                        "KYC sonucu bilinmeyen bir başvuru için geldi. ApplicationId={ApplicationId} MessageId={MessageId}",
                        result.ApplicationId, messageId);
                    break;
            }

            // 4) Onayla: mesaj kuyruktan silinir.
            await channel.BasicAckAsync(tag, multiple: false);
        }
        catch (Exception ex)
        {
            // Geçici hata (ör. veritabanı kısa süre ulaşılamaz): kuyruğa geri koy.
            logger.LogWarning(
                "KYC sonucu işlenemedi, kuyruğa geri kondu. ApplicationId={ApplicationId} Neden={Reason}",
                result.ApplicationId, ex.GetType().Name);
            if (channel.IsOpen)
            {
                await channel.BasicNackAsync(tag, multiple: false, requeue: true);
            }
        }
    }

    // RabbitMQ'ya bağlanana kadar 3 saniyede bir dene. Uygulama açılışında
    // RabbitMQ kapalı olsa da başvuru alma (HTTP) çalışmaya devam eder.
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
