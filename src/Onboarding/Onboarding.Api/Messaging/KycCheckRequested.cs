namespace YgzBank.Onboarding.Api.Messaging;

// -----------------------------------------------------------------------------
// KycCheckRequested: Onboarding'in Compliance'a gönderdiği KOMUT. (1.1)
//
// Komut ile olay (event) farkı:
//   - Komut: "ŞUNU YAP." Belli bir alıcıya gider, tek bir alıcı işler.
//     Adı emir kipinde ya da istek bildirir: KycCheckRequested.
//     -> RabbitMQ'nun kuyruk modeline uyar.
//   - Olay: "ŞU OLDU." Kimin dinlediğini bilmeden yayınlanır, birçok
//     servis bağımsız olarak dinleyebilir. Adı geçmiş zaman: ApplicationSubmitted.
//     -> Kafka'nın olay akışı modeline uyar (Aşama 1'in ilerleyen adımları).
//
// Bu tip Compliance servisiyle PAYLAŞILMIYOR (ortak proje yok). Compliance'ta
// aynı JSON biçimini okuyan kendi tanımı var. Sözleşme: JSON alanları ve
// mesaj tipi adı ("kyc.check.v1"). Bozucu bir değişiklik gerekirse yeni bir
// tip adı (v2) açılır, eski alıcılar bozulmaz.
//
// KİŞİSEL VERİ UYARISI: KYC için TCKN ve ad soyad GEREKLİ, bu yüzden mesajda
// var. Bu, mesajın RabbitMQ'nun diskinde ve yönetim arayüzünde görülebileceği
// anlamına gelir. Kuyruğu okuma yetkisi bu yüzden yalnız compliance_app'te.
// E-posta ve telefon KYC için gerekmiyor, mesaja eklenmedi (veri minimizasyonu).
// -----------------------------------------------------------------------------
public sealed record KycCheckRequested(
    // Hangi başvuru için. Sonuç (1.2) bu kimlikle geri bağlanacak.
    Guid ApplicationId,
    string NationalId,
    string FirstName,
    string LastName,
    // Komutun oluşturulduğu an. Alıcı, çok eski bir komutu fark edebilsin.
    DateTimeOffset RequestedAt)
{
    // Mesajın tipi ve sürümü. RabbitMQ mesaj başlığına (properties.type) yazılır;
    // alıcı gövdeyi açmadan neyle karşı karşıya olduğunu bilir.
    public const string MessageType = "kyc.check.v1";

    // Mesajın bırakılacağı exchange ve adres etiketi (routing key).
    // Exchange/kuyruk/bağlama infra/rabbitmq/init.sh'te kuruldu.
    public const string Exchange = "ygzbank.compliance";
    public const string RoutingKey = "kyc.check";
}
