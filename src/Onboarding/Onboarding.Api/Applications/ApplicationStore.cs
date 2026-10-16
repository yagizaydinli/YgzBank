// FirstOrDefaultAsync, AsNoTracking gibi EF Core metotları.
using Microsoft.EntityFrameworkCore;
// OnboardingDbContext bu namespace'te.
using YgzBank.Onboarding.Api.Persistence;

namespace YgzBank.Onboarding.Api.Applications;

// -----------------------------------------------------------------------------
// Başvuru deposu.
//
// Endpoint'ler verinin NEREDE saklandığını bilmez; yalnız bu arayüzü bilir.
//
// 0.2'den farkı: metotlar artık asenkron (Task döndürüyor). Bellekteki sözlüğe
// erişim nanosaniyeler sürer; veritabanına gidiş ise ağ üzerinden milisaniyeler.
// Asenkron metot beklerken thread'i bırakır, sunucu o sırada başka istekleri
// işler. Bu yüzden G/Ç (ağ, disk) yapan her metot asenkron olmalı.
//
// CancellationToken: istemci bağlantıyı keserse (ör. uygulamayı kapatırsa)
// ASP.NET Core bu jetonu iptal eder; veritabanı sorgusu da yarıda kesilir ve
// kimsenin beklemediği bir iş için kaynak harcanmaz.
// -----------------------------------------------------------------------------
public interface IApplicationStore
{
    // Yeni başvuruyu kaydeder.
    Task AddAsync(OnboardingApplication application, CancellationToken cancellationToken);

    // Kimliğe göre başvuruyu bulur; yoksa null döner.
    Task<OnboardingApplication?> FindAsync(Guid id, CancellationToken cancellationToken);

    // Bir TCKN'ye ait başvuruları en yeniden eskiye doğru döner (en fazla "limit" kadar).
    Task<IReadOnlyList<OnboardingApplication>> FindByNationalIdAsync(
        string nationalId, int limit, CancellationToken cancellationToken);
}

// -----------------------------------------------------------------------------
// PostgreSQL'de (EF Core üzerinden) çalışan depo.
//
// Bellekteki depo (InMemoryApplicationStore) 0.3'te kaldırıldı; git geçmişinde
// duruyor. Kullanılmayan kod bırakmıyoruz: okuyanın kafasını karıştırır.
//
// DI'a Scoped kaydedilir: her HTTP isteği kendi depo ve DbContext nesnesini
// alır. Veri nesnenin içinde değil veritabanında durduğu için nesnenin istek
// sonunda atılması veriyi etkilemez. Ayrı nesneler, aynı anda gelen iki isteğin
// birbirinin yarım kalmış değişikliklerini görmesini de engeller.
// -----------------------------------------------------------------------------
public sealed class EfApplicationStore(OnboardingDbContext dbContext) : IApplicationStore
{
    public async Task AddAsync(OnboardingApplication application, CancellationToken cancellationToken)
    {
        // Yeni satırı EF'in takip listesine ekle. Henüz veritabanına gitmedi.
        dbContext.Applications.Add(application);

        // Takip edilen tüm değişiklikleri tek transaction'da veritabanına yaz.
        // Burada EF bir "INSERT INTO applications ..." komutu üretir. Değerler
        // komutun içine metin olarak gömülmez, parametre olarak gider; bu yüzden
        // SQL injection mümkün değildir.
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<OnboardingApplication?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Applications
            // AsNoTracking: bu kaydı yalnız okuyacağız, değiştirmeyeceğiz. EF'in
            // değişiklik takibi için ek bellek ve işlem harcamasına gerek yok.
            .AsNoTracking()
            // "SELECT ... FROM applications WHERE id = @p LIMIT 1"; yoksa null.
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OnboardingApplication>> FindByNationalIdAsync(
        string nationalId, int limit, CancellationToken cancellationToken) =>
        await dbContext.Applications
            .AsNoTracking()
            // "WHERE national_id = @p". Bu sorgu national_id indeksini kullanır
            // (AddNationalIdIndex migration'ı); indeks olmasaydı PostgreSQL her
            // aramada tablonun TAMAMINI satır satır tarardı.
            .Where(a => a.NationalId == nationalId)
            // En yeni başvuru en üstte.
            .OrderByDescending(a => a.CreatedAt)
            // Sınırsız sonuç döndürmeyiz: tek bir istek binlerce satırı çekip
            // servisi ve ağı yormasın.
            .Take(limit)
            .ToListAsync(cancellationToken);
}
