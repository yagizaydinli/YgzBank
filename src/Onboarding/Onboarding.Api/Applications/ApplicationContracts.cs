namespace YgzBank.Onboarding.Api.Applications;

// -----------------------------------------------------------------------------
// HTTP sözleşmeleri (contract): istemciyle servis arasında gidip gelen JSON'un
// biçimi. İç model (OnboardingApplication) değişse bile bu sözleşmeler
// bilinçli olarak değiştirilmedikçe sabit kalır; istemciler bozulmaz.
// -----------------------------------------------------------------------------

// İstemcinin başvuru oluştururken gönderdiği gövde.
// Tüm alanlar "string?" (null olabilir): istemci bir alanı hiç göndermeyebilir.
// Bunu JSON okuyucunun patlamasına bırakmak yerine doğrulayıcıda yakalayıp
// "şu alan zorunlu" diye anlaşılır bir hata döneriz.
public sealed record CreateApplicationRequest(
    string? FirstName,
    string? LastName,
    string? NationalId,
    string? Email,
    string? Phone,
    string? Channel);

// Servisin başvuru bilgisi olarak dışarı verdiği cevap.
// Dikkat: TCKN'nin tamamı yok, yalnız maskelenmiş hâli var. E-posta ve telefon
// hiç yok. "Veri minimizasyonu": istemcinin ihtiyacı olmayan kişisel veriyi
// göndermeyiz; gönderilmeyen veri sızamaz.
public sealed record ApplicationResponse(
    Guid Id,
    string FullName,
    string MaskedNationalId,
    string Channel,
    string Status,
    DateTimeOffset CreatedAt)
{
    // İç modelden cevap üreten yardımcı metot. Dönüşüm tek yerde olduğu için
    // hangi alanın dışarı çıktığını kontrol etmek kolay.
    public static ApplicationResponse From(OnboardingApplication application) => new(
        application.Id,
        $"{application.FirstName} {application.LastName}",
        NationalIdValidator.Mask(application.NationalId),
        application.Channel,
        application.Status,
        application.CreatedAt);
}
