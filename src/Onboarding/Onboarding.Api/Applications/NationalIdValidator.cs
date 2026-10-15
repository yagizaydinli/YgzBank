namespace YgzBank.Onboarding.Api.Applications;

// -----------------------------------------------------------------------------
// T.C. Kimlik Numarası (TCKN) doğrulama ve maskeleme.
//
// TCKN rastgele 11 hane değildir; son iki hanesi ilk dokuz haneden hesaplanan
// kontrol haneleridir. Bu kontrol, yanlış yazılmış numaraları (bir hane
// eksik/fazla, iki hanenin yeri değişmiş) daha sisteme girmeden yakalar.
// Not: Bu, numaranın GERÇEK bir kişiye ait olduğunu kanıtlamaz; o iş KYC
// adımında (Aşama 1) yapılacak. Burada yalnız biçim kontrolü yapıyoruz.
// -----------------------------------------------------------------------------
public static class NationalIdValidator
{
    // Verilen metnin geçerli biçimde bir TCKN olup olmadığını söyler.
    public static bool IsValid(string? value)
    {
        // Boş ya da 11 karakter değilse geçersiz.
        if (value is null || value.Length != 11)
        {
            return false;
        }

        // Her karakter rakam olmalı. char.IsAsciiDigit yalnız 0-9'u kabul eder;
        // char.IsDigit ise Arapça-Hint rakamları gibi başka rakamları da kabul
        // ederdi. Beklediğimiz kümeyi dar tutmak (allowlist) güvenli bir alışkanlık.
        if (!value.All(char.IsAsciiDigit))
        {
            return false;
        }

        // Karakterleri sayıya çevir: '7' - '0' = 7.
        var d = value.Select(c => c - '0').ToArray();

        // TCKN 0 ile başlayamaz.
        if (d[0] == 0)
        {
            return false;
        }

        // 1, 3, 5, 7, 9. hanelerin toplamı (dizide 0, 2, 4, 6, 8. indeksler).
        var oddSum = d[0] + d[2] + d[4] + d[6] + d[8];

        // 2, 4, 6, 8. hanelerin toplamı (dizide 1, 3, 5, 7. indeksler).
        var evenSum = d[1] + d[3] + d[5] + d[7];

        // 10. hane kuralı: (tekler * 7 - çiftler) mod 10.
        // C#'ta negatif bir sayının % 10 sonucu negatif olabilir (ör. -3 % 10 = -3).
        // "+ 10) % 10" eklemesi sonucu her zaman 0-9 aralığına getirir.
        var tenth = ((oddSum * 7 - evenSum) % 10 + 10) % 10;
        if (d[9] != tenth)
        {
            return false;
        }

        // 11. hane kuralı: ilk 10 hanenin toplamı mod 10.
        var eleventh = d.Take(10).Sum() % 10;
        return d[10] == eleventh;
    }

    // TCKN'yi ilk 3 ve son 2 hanesi görünecek şekilde maskeler: 123******46.
    // Şube personeli doğru kişiyle konuştuğunu teyit edebilir, ama ekran
    // görüntüsü ya da log sızsa bile numaranın tamamı ortaya çıkmaz.
    public static string Mask(string nationalId) =>
        nationalId.Length == 11
            ? $"{nationalId[..3]}******{nationalId[^2..]}"
            : "***********";
}
