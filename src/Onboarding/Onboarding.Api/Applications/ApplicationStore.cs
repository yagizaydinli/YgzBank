// Birden çok iş parçacığının (thread) aynı anda güvenle kullanabileceği koleksiyonlar.
using System.Collections.Concurrent;

namespace YgzBank.Onboarding.Api.Applications;

// -----------------------------------------------------------------------------
// Başvuru deposu.
//
// Endpoint'ler verinin NEREDE saklandığını bilmez; yalnız bu arayüzü bilir.
// Bugün veriyi bellekte tutuyoruz, 0.3'te PostgreSQL'e geçeceğiz. Geçerken
// yalnız yeni bir sınıf yazıp Program.cs'teki kaydı değiştireceğiz.
// -----------------------------------------------------------------------------
public interface IApplicationStore
{
    // Yeni başvuruyu kaydeder.
    void Add(OnboardingApplication application);

    // Kimliğe göre başvuruyu bulur; yoksa null döner.
    OnboardingApplication? Find(Guid id);
}

// -----------------------------------------------------------------------------
// Bellekte (RAM'de) çalışan depo.
//
// UYARI: Veri yalnız uygulama çalıştığı sürece yaşar. Container yeniden
// başlarsa tüm başvurular kaybolur. Bu adımda bunu bilerek yapıyoruz:
// rehberdeki denemede kaybı kendin göreceksin ve 0.3'te çözeceğiz.
// -----------------------------------------------------------------------------
public sealed class InMemoryApplicationStore : IApplicationStore
{
    // Web sunucusu aynı anda birçok isteği farklı thread'lerde işler. Sıradan
    // Dictionary aynı anda yazmada bozulabilir; ConcurrentDictionary buna
    // dayanıklıdır.
    private readonly ConcurrentDictionary<Guid, OnboardingApplication> _applications = new();

    public void Add(OnboardingApplication application)
    {
        // TryAdd, anahtar zaten varsa false döner. Guid çakışması pratikte
        // imkânsız; yine de sessizce üzerine yazmak yerine hata vermek doğru.
        if (!_applications.TryAdd(application.Id, application))
        {
            throw new InvalidOperationException("Aynı kimlikle başvuru zaten var.");
        }
    }

    // Bulursa başvuruyu, bulamazsa null döner.
    public OnboardingApplication? Find(Guid id) =>
        _applications.TryGetValue(id, out var application) ? application : null;
}
