using Microsoft.EntityFrameworkCore;
using YgzBank.Onboarding.Api.Persistence;

namespace YgzBank.Onboarding.Api.Messaging;

// -----------------------------------------------------------------------------
// OutboxRelay: giden kutusundaki notları RabbitMQ'ya taşıyan görevli. (1.2)
//
// Sade hâli: Her saniye dolaptaki "giden kutusu" çekmecesine bakar.
// Gönderilmemiş not varsa sırayla not kutusuna (RabbitMQ) bırakır ve
// "gönderildi" diye işaretler. Not kutusu bozuksa notu çekmecede bırakır,
// bir sonraki turda tekrar dener. Not hiçbir zaman kaybolmaz.
//
// Onboarding uygulamasının İÇİNDE, arka planda çalışan bir iş
// (BackgroundService). HTTP isteklerinden bağımsız döner.
//
// ÖNEMLİ ÖZELLİK: "en az bir kez" gönderim.
// Sıra şöyle: (1) notu RabbitMQ'ya gönder, (2) veritabanında "gönderildi"
// diye işaretle. İkisinin arasında uygulama çökerse, not gönderilmiş ama
// işaretlenmemiş olur ve bir sonraki turda TEKRAR gönderilir. Bu yüzden
// alıcı (Compliance) aynı notu iki kez alabilir. Not kimliği (MessageId) her
// iki gönderimde de aynı olduğu için alıcı bunu fark edebilir. Outbox
// "kaybetme"yi çözer; "tekrar"ı alıcı çözer (idempotent alıcı, 1.3).
// -----------------------------------------------------------------------------
public sealed class OutboxRelay(
    IServiceScopeFactory scopeFactory,
    RabbitMqPublisher publisher,
    ILogger<OutboxRelay> logger) : BackgroundService
{
    // Kaç saniyede bir bakılacak. Kısa olursa not daha çabuk gider ama
    // veritabanına daha sık sorgu atılır. 1 saniye: öğrenme için yeterince hızlı.
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    // Bir turda en fazla kaç not taşınacak. Birikmiş binlerce not tek
    // transaction'a sığdırılmaya çalışılmasın.
    private const int BatchSize = 20;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Outbox görevlisi başladı. Aralık={Interval}", PollInterval);

        // PeriodicTimer: her "tik"te bir tur. Bir tur uzun sürerse turlar
        // üst üste binmez; sonraki tik, önceki tur bitince beklenir.
        using var timer = new PeriodicTimer(PollInterval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RelayBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Uygulama kapanıyor; normal.
                break;
            }
            catch (Exception ex)
            {
                // Beklenmeyen bir hata (ör. veritabanı kısa süre ulaşılamaz).
                // Görevli DURMAMALI: logla ve bir sonraki turda tekrar dene.
                logger.LogError(ex, "Outbox turu başarısız; bir sonraki turda tekrar denenecek.");
            }
        }
    }

    // Tek bir tur: bekleyen notları al, gönder, işaretle.
    private async Task RelayBatchAsync(CancellationToken stoppingToken)
    {
        // BackgroundService Singleton gibi yaşar; DbContext ise Scoped. Her tur
        // için yeni bir "scope" açıp o tura özel DbContext alıyoruz. (Singleton
        // içinde tek bir DbContext'i sonsuza dek tutmak, değişiklik takibini
        // şişirir ve kopan bağlantılardan kurtulamaz.)
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OnboardingDbContext>();

        // Satırları kilitleyeceğimiz için açık bir transaction başlatıyoruz.
        await using var transaction = await db.Database.BeginTransactionAsync(stoppingToken);

        // Bekleyen notları en eskiden başlayarak al.
        //
        // FOR UPDATE: okuduğumuz satırları bu transaction bitene kadar kilitle.
        // SKIP LOCKED: başka bir görevlinin kilitlediği satırları BEKLEME, atla.
        // Neden? Onboarding'den birden çok kopya (instance) çalışırsa her
        // birinin kendi görevlisi olur. Bu iki ifade sayesinde iki görevli aynı
        // notu aynı anda göndermez; her biri farklı notları alır.
        //
        // FromSql'deki {BatchSize} metne gömülmez, SQL parametresine dönüşür.
        var pending = await db.OutboxMessages
            .FromSql($"""
                SELECT * FROM outbox_messages
                WHERE sent_at IS NULL
                ORDER BY occurred_at
                LIMIT {BatchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(stoppingToken);

        if (pending.Count == 0)
        {
            // Gönderilecek not yok. Transaction hiçbir şey değiştirmeden kapanır.
            return;
        }

        var sent = 0;
        foreach (var message in pending)
        {
            try
            {
                // Notu RabbitMQ'ya bırak. Not kimliği MessageId olarak gider.
                await publisher.PublishRawAsync(
                    message.Exchange, message.RoutingKey, message.Type, message.Id, message.Payload,
                    stoppingToken);
                message.MarkSent();
                sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Gönderilemedi (ör. RabbitMQ kapalı). Denemeyi ve hatanın
                // TÜRÜNÜ kaydet (mesaj metni kişisel veri içerebilir, yazmıyoruz).
                message.MarkFailed(ex.GetType().Name);
                logger.LogWarning(
                    "Outbox notu gönderilemedi, sonraki turda tekrar denenecek. OutboxMessageId={OutboxMessageId} Deneme={Attempts} Neden={Reason}",
                    message.Id, message.Attempts, ex.GetType().Name);

                // Sıradaki notları bu turda DENEME: RabbitMQ kapalıysa hepsi
                // başarısız olur. Ayrıca sırayı korumak istiyoruz: eski not
                // gitmeden yenisi gitmesin.
                break;
            }
        }

        // "Gönderildi" ve "denendi" işaretlerini yaz, kilitleri bırak.
        await db.SaveChangesAsync(stoppingToken);
        await transaction.CommitAsync(stoppingToken);

        if (sent > 0)
        {
            logger.LogInformation("Outbox: {Sent} not RabbitMQ'ya taşındı.", sent);
        }
    }
}
