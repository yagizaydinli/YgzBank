// HttpRetryStrategyOptions, HttpCircuitBreakerStrategyOptions, AddResilienceHandler.
using Microsoft.Extensions.Http.Resilience;
// DelayBackoffType ve hat (pipeline) kurucusu.
using Polly;

namespace YgzBank.Customer.Api.Onboarding;

// -----------------------------------------------------------------------------
// Onboarding'e giden HTTP çağrılarının dayanıklılık (resilience) hattı. (0.5)
//
// 0.4'te gördüğümüz iki sorun:
//   - Onboarding DONMUŞKEN Müşteri 360 100 saniye bekledi.
//   - Onboarding KAPALIYKEN her istek yine Onboarding'i denedi ve hata aldı.
//
// Çözüm, isteği saran dört katmanlı bir hat. Sıra ÖNEMLİ: dıştan içe doğru
// eklenir, istek dıştan içe, cevap içten dışa geçer.
//
//   [1 Toplam zaman aşımı 3 sn]
//      [2 Yeniden deneme: en fazla 2 kez daha]
//         [3 Devre kesici]
//            [4 Deneme başına zaman aşımı 1 sn]
//               -> HTTP isteği -> Onboarding
//
// Neden bu sıra?
//   - Toplam zaman aşımı EN DIŞTA: denemeler ve aralarındaki beklemeler dahil
//     kullanıcının en fazla ne kadar bekleyeceğini o belirler.
//   - Deneme başına zaman aşımı EN İÇTE: tek bir donmuş denemenin bütün süreyi
//     yemesini engeller; süresi dolan deneme "başarısız" sayılır ve yeniden
//     denenebilir.
//   - Devre kesici yeniden denemenin İÇİNDE: her deneme ayrı ayrı sayılır.
//     Devre açıkken yapılan denemeler anında reddedilir, Onboarding'e hiç gitmez.
//
// Sayılar öğrenmek için küçük seçildi (denemede etkilerini hemen görelim).
// Gerçek değerler, Onboarding'in normal cevap süresi ölçülerek belirlenir.
// -----------------------------------------------------------------------------
public static class OnboardingResilience
{
    // Hattın adı. Loglarda ve ölçümlerde bu adla görünür.
    public const string PipelineName = "onboarding";

    // Hattı HttpClient kaydına ekleyen extension metot (Program.cs'te çağrılıyor).
    public static IHttpClientBuilder AddOnboardingResilience(this IHttpClientBuilder builder)
    {
        builder.AddResilienceHandler(PipelineName, pipeline =>
        {
            // 1) TOPLAM ZAMAN AŞIMI: bütün denemeler dahil en fazla 3 saniye.
            //    Süre dolarsa TimeoutRejectedException fırlatılır.
            pipeline.AddTimeout(TimeSpan.FromSeconds(3));

            // 2) YENİDEN DENEME (retry): geçici hatalarda tekrar dene.
            pipeline.AddRetry(new HttpRetryStrategyOptions
            {
                // İlk denemeden sonra en fazla 2 deneme daha (toplam 3).
                MaxRetryAttempts = 2,

                // Bekleme her seferinde katlanır: ~200 ms, ~400 ms...
                // Sabit aralıkla hemen tekrar denemek, zaten zorlanan servisi
                // daha da yorar.
                BackoffType = DelayBackoffType.Exponential,
                Delay = TimeSpan.FromMilliseconds(200),

                // Jitter: beklemeye küçük bir rastgelelik ekle. Yüzlerce istemci
                // aynı anda hata alıp TAM AYNI anda tekrar denerse servis bir
                // dalgayla daha vurulur ("thundering herd"). Rastgelelik dalgayı dağıtır.
                UseJitter = true,

                // Hangi hatalar yeniden denenir? Varsayılan (değiştirmedik):
                // bağlantı hataları, zaman aşımı, 5xx, 408 ve 429. 400 ya da
                // 404 gibi 4xx hatalar yeniden DENENMEZ: isteğimiz yanlışsa
                // tekrar göndermek sonucu değiştirmez.
                //
                // DİKKAT: Yeniden deneme yalnız tekrarlanması güvenli isteklerde
                // yapılır. Bizim isteğimiz POST ama yalnız OKUMA yapıyor (arama);
                // iki kez çalışması zarar vermez. "Başvuru oluştur" gibi bir POST
                // yeniden denenseydi, ilk deneme aslında başarılı olmuş ama cevabı
                // yolda kaybolmuşsa İKİ başvuru oluşurdu. Bunun çözümü (idempotency
                // anahtarı) Aşama 2'de.
            });

            // 3) DEVRE KESİCİ (circuit breaker): sürekli hata veren servise bir
            //    süre hiç gitme. Evdeki sigorta gibi:
            //    - Kapalı (Closed): normal; istekler geçer, hatalar sayılır.
            //    - Açık (Open): hata oranı eşiği aştı; istekler Onboarding'e HİÇ
            //      gitmeden anında BrokenCircuitException ile reddedilir.
            //    - Yarı açık (Half-Open): bekleme süresi bitti; TEK bir deneme
            //      isteği geçer. Başarılıysa devre kapanır, değilse yeniden açılır.
            //    Faydası iki yönlü: Customer boşuna beklemez, zorlanan Onboarding
            //    de toparlanmak için nefes alır.
            pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                // Son 30 saniyedeki denemelerin...
                SamplingDuration = TimeSpan.FromSeconds(30),
                // ...en az 4 tanesi gerçekleşmişse (çok az örnekle karar verme)...
                MinimumThroughput = 4,
                // ...ve yarısı ya da fazlası başarısızsa devreyi aç.
                FailureRatio = 0.5,
                // Devre 15 saniye açık kalır, sonra yarı açığa geçer.
                BreakDuration = TimeSpan.FromSeconds(15),
            });

            // 4) DENEME BAŞINA ZAMAN AŞIMI: tek bir deneme en fazla 1 saniye.
            //    Onboarding'in normal cevabı 20-170 ms; 1 saniye bol bir pay.
            pipeline.AddTimeout(TimeSpan.FromSeconds(1));
        });

        return builder;
    }
}
