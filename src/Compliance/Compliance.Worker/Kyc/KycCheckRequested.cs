namespace YgzBank.Compliance.Worker.Kyc;

// -----------------------------------------------------------------------------
// Onboarding'den gelen KYC komutunun Compliance tarafındaki tanımı.
//
// Onboarding'deki KycCheckRequested sınıfının KOPYASI DEĞİL, aynı JSON
// biçimini okuyan bağımsız bir tanım. İki servis arasındaki sözleşme koddan
// değil, mesajın biçiminden ve tip adından ("kyc.check.v1") ibaret.
// Onboarding mesaja yeni bir alan eklerse burası bozulmaz (tolerant reader).
// -----------------------------------------------------------------------------
public sealed record KycCheckRequested(
    Guid ApplicationId,
    string NationalId,
    string FirstName,
    string LastName,
    DateTimeOffset RequestedAt)
{
    // Bu tanımın okuyabildiği mesaj tipi. Başka tipte mesaj gelirse işlenmez.
    public const string MessageType = "kyc.check.v1";

    // Dinlenen kuyruk (infra/rabbitmq/init.sh'te kuruldu).
    public const string Queue = "compliance.kyc-check";
}
