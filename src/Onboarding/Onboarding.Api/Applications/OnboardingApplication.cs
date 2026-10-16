// Başvuru (onboarding application) ile ilgili tüm tipler bu namespace'te.
namespace YgzBank.Onboarding.Api.Applications;

// -----------------------------------------------------------------------------
// OnboardingApplication: bir hesap açılış başvurusunun servis içindeki hâli.
//
// "record": verileri taşıyan, oluşturulduktan sonra değişmeyen (immutable) tip.
// Başvurunun bir alanını değiştirmek isteyen, yeni bir kopya üretmek zorundadır;
// böylece bir yerde yanlışlıkla değiştirilip başka yerde bozuk görünmez.
//
// Bu tip DIŞARIYA (HTTP cevabına) doğrudan verilmez. Dışarıya ne gideceğine
// ApplicationResponse karar verir; böylece TCKN gibi alanlar kazara sızmaz.
// -----------------------------------------------------------------------------
public sealed record OnboardingApplication(
    // Başvurunun benzersiz kimliği. Sunucu üretir, istemci belirlemez.
    Guid Id,
    // Ad ve soyad, baştaki/sondaki boşluklar temizlenmiş hâlde.
    string FirstName,
    string LastName,
    // T.C. Kimlik No. Kişisel veri (PII): loglara ve cevaplara açık yazılmaz.
    string NationalId,
    // E-posta, küçük harfe çevrilmiş hâlde (aynı adresin iki farklı yazımı olmasın).
    string Email,
    // Cep telefonu, başında 0 olmadan 10 hane: 5XXXXXXXXX.
    string Phone,
    // Başvurunun geldiği kanal: "MOBILE" (müşteri uygulaması) ya da "BRANCH" (şube).
    string Channel,
    // Başvurunun durumu. Olası değerler ApplicationStatuses'ta.
    string Status,
    // Oluşturulma anı. DateTimeOffset saat dilimini de taşır; sunucular farklı
    // bölgelerde olsa bile zaman karışmaz.
    DateTimeOffset CreatedAt);

// -----------------------------------------------------------------------------
// Başvurunun alabileceği durumlar. (1.3)
//
//   Submitted ──KYC geçti──>   KycPassed
//       └──────KYC geçmedi──> KycRejected
//
// Yalnız Submitted'dan çıkış var. KycPassed ya da KycRejected olmuş bir
// başvuru, aynı KYC sonucu ikinci kez gelse bile değişmez. Bu kural, tekrar
// gelen mesajlara karşı ilk savunmamız (KycResultConsumer'a bkz.).
// AML, müşteri kaydı, hesap açma gibi adımlar geldikçe yeni durumlar eklenecek.
// -----------------------------------------------------------------------------
public static class ApplicationStatuses
{
    public const string Submitted = "Submitted";
    public const string KycPassed = "KycPassed";
    public const string KycRejected = "KycRejected";
}
