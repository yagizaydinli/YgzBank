namespace YgzBank.Compliance.Worker.Kyc;

// -----------------------------------------------------------------------------
// KycCompleted: Compliance'ın Onboarding'e geri bildirdiği KYC sonucu. (1.3)
//
// Sade hâli: Kontrol odası işini bitirince başvuru masasına ters yönde bir not
// bırakıyor: "Şu başvurunun kontrol sonucu: geçti / geçmedi."
//
// Kişisel veri YOK: TCKN ve ad soyad bu mesajda gerekmiyor. Onboarding
// başvuruyu kimliğinden (ApplicationId) bulur. Gerekmeyen veri gönderilmez.
// -----------------------------------------------------------------------------
public sealed record KycCompleted(
    // Hangi başvuru.
    Guid ApplicationId,
    // "Passed" ya da "Rejected".
    string Outcome,
    // Kontrolün bittiği an.
    DateTimeOffset CheckedAt)
{
    public const string MessageType = "kyc.completed.v1";

    // Onboarding'e giden mesajların exchange'i ve bu mesajın adres etiketi
    // (infra/rabbitmq/init.sh'te kuruldu).
    public const string Exchange = "ygzbank.onboarding";
    public const string RoutingKey = "kyc.completed";
}
