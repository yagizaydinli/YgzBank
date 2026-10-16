namespace YgzBank.Customer.Api.Customers;

// -----------------------------------------------------------------------------
// CustomerProfile: bankanın müşteri kaydı (CRM'deki müşteri kartı).
//
// Adı neden "Customer" değil? Servisin namespace'i zaten YgzBank.Customer;
// aynı adlı bir sınıf, derleyicinin "Customer namespace'i mi, sınıf mı?" diye
// karıştırmasına yol açar.
//
// Onboarding'deki başvurudan farkı: başvuru bir TALEP, müşteri ise bankanın
// tanıdığı bir KİŞİ. Bir kişinin birden çok başvurusu olabilir ama tek bir
// müşteri kaydı olur (TCKN benzersiz).
// -----------------------------------------------------------------------------
public sealed record CustomerProfile(
    // Müşterinin bankadaki kimliği. Sunucu üretir.
    Guid Id,
    // T.C. Kimlik No. Kişisel veri: loglanmaz, cevaplarda maskeli.
    string NationalId,
    string FirstName,
    string LastName,
    DateTimeOffset CreatedAt);
