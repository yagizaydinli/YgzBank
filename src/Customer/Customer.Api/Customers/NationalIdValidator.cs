namespace YgzBank.Customer.Api.Customers;

// -----------------------------------------------------------------------------
// TCKN doğrulama ve maskeleme. Algoritmanın satır satır açıklaması Onboarding
// servisindeki aynı adlı dosyada.
//
// BU DOSYA BİLİNÇLİ BİR KOPYA. Neden ortak bir kütüphaneye (ör. YgzBank.Shared)
// koymadık?
//   - Ortak kütüphane iki servisi derleme zamanında birbirine bağlar: kütüphane
//     değişince iki servis de yeniden derlenip birlikte yayınlanmak zorunda kalır.
//     Microservice'e bölmenin amacı tam olarak bağımsız yayınlamaktı.
//   - "Ortak" diye başlayan kütüphaneler zamanla her şeyin konduğu bir çekmeceye
//     dönüşür ve servisleri gizlice birbirine bağlar.
//   - 40 satırlık, nadiren değişen bir algoritmayı kopyalamanın bedeli küçük.
// Kural: İş mantığı kopyalanmaz (o servisin sahibi kimse orada kalır); bunun
// gibi küçük, kararlı yardımcılar kopyalanabilir. Gerçek ortak kod gerekirse
// sürümlü bir NuGet paketi olarak yayınlanır.
// -----------------------------------------------------------------------------
public static class NationalIdValidator
{
    public static bool IsValid(string? value)
    {
        if (value is null || value.Length != 11 || !value.All(char.IsAsciiDigit))
        {
            return false;
        }

        var d = value.Select(c => c - '0').ToArray();
        if (d[0] == 0)
        {
            return false;
        }

        var oddSum = d[0] + d[2] + d[4] + d[6] + d[8];
        var evenSum = d[1] + d[3] + d[5] + d[7];
        var tenth = ((oddSum * 7 - evenSum) % 10 + 10) % 10;
        return d[9] == tenth && d[10] == d.Take(10).Sum() % 10;
    }

    public static string Mask(string nationalId) =>
        nationalId.Length == 11
            ? $"{nationalId[..3]}******{nationalId[^2..]}"
            : "***********";
}
