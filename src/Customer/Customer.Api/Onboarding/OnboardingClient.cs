// PostAsJsonAsync, ReadFromJsonAsync gibi JSON yardımcıları.
using System.Net.Http.Json;

namespace YgzBank.Customer.Api.Onboarding;

// -----------------------------------------------------------------------------
// Onboarding servisinden gelen başvuru özeti.
//
// Onboarding'in cevabında başka alanlar da var (fullName, maskedNationalId).
// Biz yalnız ihtiyacımız olanları tanımlıyoruz; JSON okuyucu tanımadığı alanları
// yok sayar. Buna "tolerant reader" denir: Onboarding cevabına yeni bir alan
// eklediğinde Customer bozulmaz. Onboarding'in C# sınıfını paylaşmıyoruz; iki
// servis arasındaki sözleşme koddan değil, JSON'un biçiminden ibaret.
// -----------------------------------------------------------------------------
public sealed record ApplicationSummary(
    Guid Id,
    string Channel,
    string Status,
    DateTimeOffset CreatedAt);

// -----------------------------------------------------------------------------
// OnboardingClient: Onboarding servisine HTTP istekleri atan "typed client".
//
// HttpClient'ı biz "new" ile oluşturmuyoruz; Program.cs'teki AddHttpClient
// ile IHttpClientFactory üretip veriyor. Neden?
//   - Her istekte "new HttpClient()" yapıp atmak, işletim sisteminin bağlantı
//     kaynaklarını (socket) tüketir: yoğun trafikte "socket exhaustion".
//   - Tek bir HttpClient'ı sonsuza dek tutmak ise DNS değişikliklerini kaçırır.
//   - Fabrika alttaki bağlantı havuzunu yönetir ve ikisini de çözer.
// -----------------------------------------------------------------------------
public sealed class OnboardingClient(HttpClient httpClient)
{
    // Bir TCKN'ye ait başvuruları Onboarding'den ister.
    public async Task<IReadOnlyList<ApplicationSummary>> GetApplicationsByNationalIdAsync(
        string nationalId, CancellationToken cancellationToken)
    {
        // POST /api/v1/applications/search, gövde: {"nationalId":"..."}
        // TCKN adreste değil gövdede (Onboarding'deki açıklamaya bkz.).
        // Adres göreli; taban adres (http://onboarding:8080) Program.cs'te verildi.
        using var response = await httpClient.PostAsJsonAsync(
            "/api/v1/applications/search",
            new { nationalId },
            cancellationToken);

        // 2xx değilse HttpRequestException fırlat. Hatayı sessizce yutup boş
        // liste dönmek, kullanıcıya "başvurusu yok" diye YANLIŞ bilgi göstermek olurdu.
        response.EnsureSuccessStatusCode();

        // Gövdeyi listeye çevir. Gövde boşsa (beklenmez) boş liste.
        return await response.Content.ReadFromJsonAsync<List<ApplicationSummary>>(cancellationToken) ?? [];
    }
}
