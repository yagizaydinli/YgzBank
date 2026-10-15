// Regex sınıfı bu namespace'te.
using System.Text.RegularExpressions;

namespace YgzBank.Onboarding.Api.Applications;

// -----------------------------------------------------------------------------
// Başvuru isteğinin doğrulanması.
//
// Güvenli yazılımın ilk kuralı: dışarıdan gelen HİÇBİR veriye güvenme.
// Burada "allowlist" yaklaşımı kullanıyoruz: kötü karakterleri tek tek yasaklamak
// (denylist) yerine, kabul ettiğimiz biçimi tarif ediyoruz; geri kalan her şey
// reddediliyor. Uzunluk sınırları da çok büyük girdilerle sistemi yorma
// girişimlerini en baştan keser.
//
// "partial class": [GeneratedRegex] özelliği, düzenli ifadeyi derleme anında
// koda çevirir. Çalışma anında derlemekten hızlıdır ve hata derlemede çıkar.
// -----------------------------------------------------------------------------
public static partial class ApplicationValidator
{
    // Kabul edilen kanallar. Büyük/küçük harf duyarlı: "MOBILE" geçer, "mobile" geçmez.
    private static readonly string[] AllowedChannels = ["MOBILE", "BRANCH"];

    // İsteği doğrular. Hata yoksa boş sözlük döner; varsa alan adı -> mesajlar.
    // Bu biçim, ASP.NET Core'un Results.ValidationProblem metodunun beklediği
    // biçimdir ve cevapta "errors" alanı olarak istemciye gider.
    public static Dictionary<string, string[]> Validate(CreateApplicationRequest request)
    {
        // Hataları biriktireceğimiz sözlük. İlk hatada durmak yerine hepsini
        // topluyoruz ki kullanıcı formu tek seferde düzeltebilsin.
        var errors = new Dictionary<string, string[]>();

        // Ad: zorunlu, 2-50 karakter, yalnız harf, boşluk, kesme işareti ve tire.
        if (!IsValidName(request.FirstName))
        {
            errors["firstName"] = ["Ad 2-50 karakter olmalı ve yalnız harf içermelidir."];
        }

        // Soyad: aynı kural.
        if (!IsValidName(request.LastName))
        {
            errors["lastName"] = ["Soyad 2-50 karakter olmalı ve yalnız harf içermelidir."];
        }

        // TCKN: biçim ve kontrol haneleri.
        if (!NationalIdValidator.IsValid(request.NationalId?.Trim()))
        {
            errors["nationalId"] = ["Geçerli bir T.C. Kimlik Numarası girin."];
        }

        // E-posta: zorunlu, en fazla 254 karakter (e-posta standardının sınırı).
        var email = request.Email?.Trim();
        if (string.IsNullOrEmpty(email) || email.Length > 254 || !EmailRegex().IsMatch(email))
        {
            errors["email"] = ["Geçerli bir e-posta adresi girin."];
        }

        // Telefon: 5 ile başlayan 10 hane (Türkiye cep telefonu, başında 0 olmadan).
        if (request.Phone is null || !PhoneRegex().IsMatch(request.Phone.Trim()))
        {
            errors["phone"] = ["Telefon 5 ile başlayan 10 haneli olmalıdır (ör. 5321234567)."];
        }

        // Kanal: yalnız listedeki değerler.
        if (request.Channel is null || !AllowedChannels.Contains(request.Channel))
        {
            errors["channel"] = ["Kanal MOBILE ya da BRANCH olmalıdır."];
        }

        return errors;
    }

    // Ad/soyad kontrolü: boşluklar temizlendikten sonra uzunluk ve karakter kuralı.
    private static bool IsValidName(string? value)
    {
        var trimmed = value?.Trim();
        return trimmed is { Length: >= 2 and <= 50 } && NameRegex().IsMatch(trimmed);
    }

    // \p{L}: herhangi bir dildeki harf (Türkçe ç, ğ, ı, ö, ş, ü dahil).
    // İzin verilenler: harf, boşluk, kesme işareti (O'Neil), tire (Ayşe-Nur).
    // ^ ve $: kuralın metnin TAMAMINA uyması gerekir, bir parçasına değil.
    [GeneratedRegex(@"^[\p{L} '\-]+$")]
    private static partial Regex NameRegex();

    // Basit ve bilinçli olarak sıkı bir e-posta kalıbı: boşluk içermeyen
    // "yerel@alan.uzanti". Kusursuz e-posta regex'i yoktur; asıl doğrulama,
    // ileride adrese gönderilecek doğrulama koduyla (OTP) yapılacak.
    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailRegex();

    // 5 ile başlayan, toplam 10 rakam. [0-9] yazıyoruz, \d değil: \d başka
    // alfabelerin rakamlarını da kabul eder.
    [GeneratedRegex(@"^5[0-9]{9}$")]
    private static partial Regex PhoneRegex();
}
