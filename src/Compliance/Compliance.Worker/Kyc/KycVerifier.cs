namespace YgzBank.Compliance.Worker.Kyc;

// KYC kontrolünün sonucu.
public enum KycOutcome
{
    // Kişi nüfus kaydında bulundu, bilgiler eşleşti.
    Passed,
    // Kişi bulunamadı ya da bilgiler eşleşmedi.
    Rejected,
}

// -----------------------------------------------------------------------------
// KYC (Know Your Customer: müşterini tanı) kontrolünü yapan sınıf.
//
// GERÇEKTE: Nüfus kayıt sistemine (MERNİS / KPS) TCKN, ad, soyad ve doğum
// yılıyla sorgu atılır. Bu dış servis yavaştır (saniyeler), zaman zaman
// cevap vermez ve kota uygular. Compliance'ın Onboarding'den ayrı bir servis
// olmasının ve kuyrukla beslenmesinin sebebi tam olarak bu: yavaş ve kırılgan
// bir dış bağımlılığı, başvuru alma akışından AYIRMAK.
//
// BURADA: Dış servisi TAKLİT ediyoruz (simülasyon):
//   - Her sorgu 1,5-3 saniye sürer (yavaş dış servis).
//   - TCKN 9 ile başlıyorsa "kayıt bulunamadı" (Rejected); diğerleri Passed.
//     Deneme kuralı; gerçek bir kuralla ilgisi yok.
// -----------------------------------------------------------------------------
public sealed class KycVerifier
{
    public async Task<KycOutcome> VerifyAsync(KycCheckRequested request, CancellationToken cancellationToken)
    {
        // Yavaş dış servis: 1500-3000 ms arası rastgele bekle.
        // CancellationToken: servis kapanıyorsa beklemeyi yarıda kes.
        await Task.Delay(Random.Shared.Next(1500, 3001), cancellationToken);

        return request.NationalId.StartsWith('9') ? KycOutcome.Rejected : KycOutcome.Passed;
    }
}
