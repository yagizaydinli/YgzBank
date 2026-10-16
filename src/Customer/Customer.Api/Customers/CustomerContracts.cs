// ApplicationSummary bu namespace'te.
using YgzBank.Customer.Api.Onboarding;

namespace YgzBank.Customer.Api.Customers;

// -----------------------------------------------------------------------------
// Customer servisinin HTTP sözleşmeleri.
// -----------------------------------------------------------------------------

// Şube personelinin yeni müşteri kaydederken gönderdiği gövde.
public sealed record CreateCustomerRequest(
    string? FirstName,
    string? LastName,
    string? NationalId);

// Müşteri bilgisinin dışarı verilen hâli: TCKN maskeli.
public sealed record CustomerResponse(
    Guid Id,
    string FullName,
    string MaskedNationalId,
    DateTimeOffset CreatedAt)
{
    public static CustomerResponse From(CustomerProfile customer) => new(
        customer.Id,
        $"{customer.FirstName} {customer.LastName}",
        NationalIdValidator.Mask(customer.NationalId),
        customer.CreatedAt);
}

// Müşteri 360 ekranının verisi: müşterinin kendisi (Customer servisinin kendi
// veritabanından) + başvuruları (Onboarding servisinden HTTP ile).
// İki farklı servisin verisi burada, uygulama kodunda birleşiyor; veritabanında
// bir JOIN ile birleştirmek mümkün değil (database per service).
//
// 0.5: Onboarding'e ulaşılamazsa ekran tamamen hata vermez (graceful degradation):
//   - ApplicationsAvailable = false
//   - Applications = null
// "null" ile "boş liste" BİLEREK farklı:
//   []   -> "Bu müşterinin başvurusu YOK."  (bildiğimiz bir gerçek)
//   null -> "Başvuruları şu an BİLMİYORUZ." (Onboarding'e ulaşılamadı)
// Ulaşamadığımızda boş liste dönseydik, şube personeline yanlış bilgi vermiş
// olurduk: "başvurusu yok" sanıp yeni başvuru açtırabilirdi.
public sealed record CustomerOverviewResponse(
    CustomerResponse Customer,
    IReadOnlyList<ApplicationSummary>? Applications,
    bool ApplicationsAvailable);
