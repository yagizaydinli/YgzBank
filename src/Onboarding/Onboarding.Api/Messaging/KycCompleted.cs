namespace YgzBank.Onboarding.Api.Messaging;

// -----------------------------------------------------------------------------
// Compliance'tan gelen KYC sonucunun Onboarding tarafındaki tanımı. (1.3)
// Compliance'taki KycCompleted ile aynı JSON biçimini okur; kod paylaşılmıyor.
// -----------------------------------------------------------------------------
public sealed record KycCompleted(
    Guid ApplicationId,
    // "Passed" ya da "Rejected".
    string Outcome,
    DateTimeOffset CheckedAt)
{
    // Okunabilen mesaj tipi.
    public const string MessageType = "kyc.completed.v1";

    // Dinlenen kuyruk (infra/rabbitmq/init.sh'te kuruldu).
    public const string Queue = "onboarding.kyc-result";
}
