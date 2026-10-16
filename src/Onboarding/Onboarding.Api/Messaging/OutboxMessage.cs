using System.Text.Json;

namespace YgzBank.Onboarding.Api.Messaging;

// -----------------------------------------------------------------------------
// OutboxMessage: "giden kutusu"ndaki bir not. (1.2)
//
// Sade hâli: Başvuru masası, kontrol odasına bırakılacak notu artık doğrudan
// not kutusuna (RabbitMQ) götürmüyor. Notu, başvuruyla AYNI ANDA kendi
// dolabındaki "giden kutusu" çekmecesine koyuyor. Ayrı bir görevli
// (OutboxRelay) çekmecedeki gönderilmemiş notları sırayla not kutusuna taşıyor.
//
// Neden? 1.1'deki sorun (dual write): başvuruyu dolaba yazmak ve notu kutuya
// bırakmak İKİ AYRI işti. Biri başarılı, öteki başarısız olabiliyordu. Şimdi
// ikisi de aynı veritabanına, aynı transaction'da yazılıyor: ya ikisi birden
// kaydedilir ya hiçbiri. Not kutusu bozuksa not çekmecede bekler, kaybolmaz.
//
// Bu sınıf record değil class: SentAt, Attempts ve LastError gönderim
// sırasında değişiyor.
// -----------------------------------------------------------------------------
public sealed class OutboxMessage
{
    // Notun kimliği. RabbitMQ'ya MessageId olarak da gider: alıcı aynı notu
    // ikinci kez alırsa (en az bir kez teslim) bu kimlikle fark edebilir.
    public Guid Id { get; private set; }

    // Mesaj tipi ve sürümü, ör. "kyc.check.v1".
    public string Type { get; private set; } = "";

    // Nereye gidecek: exchange ve adres etiketi (routing key).
    public string Exchange { get; private set; } = "";
    public string RoutingKey { get; private set; } = "";

    // Mesajın gövdesi, JSON metni olarak. RabbitMQ'ya aynen bu gider.
    public string Payload { get; private set; } = "";

    // Notun yazıldığı an. Notlar bu sırayla gönderilir.
    public DateTimeOffset OccurredAt { get; private set; }

    // Gönderildiği an. null = henüz gönderilmedi (çekmecede bekliyor).
    public DateTimeOffset? SentAt { get; private set; }

    // Kaç kez gönderilmeye çalışıldı ve son hata neydi. Takılıp kalan notları
    // fark etmek için. Hata metnine kişisel veri yazılmaz; yalnız hata türü.
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }

    // EF Core'un veritabanından okurken kullandığı boş yapıcı.
    private OutboxMessage() { }

    // Yeni bir not oluşturur. Gövde burada JSON'a çevrilir; böylece gönderen
    // görevli mesajın C# tipini bilmek zorunda kalmaz, yalnız metni taşır.
    public static OutboxMessage Create<T>(string type, string exchange, string routingKey, T message) => new()
    {
        Id = Guid.NewGuid(),
        Type = type,
        Exchange = exchange,
        RoutingKey = routingKey,
        // JsonSerializerOptions.Web: camelCase alan adları (alıcı servisler bunu bekliyor).
        Payload = JsonSerializer.Serialize(message, JsonSerializerOptions.Web),
        OccurredAt = DateTimeOffset.UtcNow,
    };

    // Not kutusuna başarıyla bırakıldı.
    public void MarkSent()
    {
        SentAt = DateTimeOffset.UtcNow;
        Attempts++;
        LastError = null;
    }

    // Bırakılamadı; bir sonraki turda tekrar denenecek.
    public void MarkFailed(string error)
    {
        Attempts++;
        LastError = error;
    }
}
