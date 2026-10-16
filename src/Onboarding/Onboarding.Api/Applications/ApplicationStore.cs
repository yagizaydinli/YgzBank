// FirstOrDefaultAsync, AsNoTracking gibi EF Core metotları.
using Microsoft.EntityFrameworkCore;
// OutboxMessage bu namespace'te.
using YgzBank.Onboarding.Api.Messaging;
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
    // Yeni başvuruyu ve onunla birlikte gönderilecek notları (giden kutusu)
    // TEK transaction'da kaydeder: ya hepsi yazılır ya hiçbiri. (1.2)
    Task AddAsync(
        OnboardingApplication application,
        IReadOnlyList<OutboxMessage> outboxMessages,
        CancellationToken cancellationToken);

    // Kimliğe göre başvuruyu bulur; yoksa null döner.
    Task<OnboardingApplication?> FindAsync(Guid id, CancellationToken cancellationToken);

    // Bir TCKN'ye ait başvuruları en yeniden eskiye doğru döner (en fazla "limit" kadar).
    Task<IReadOnlyList<OnboardingApplication>> FindByNationalIdAsync(
        string nationalId, int limit, CancellationToken cancellationToken);

    // KYC sonucunu uygular: başvuru Submitted ise durumunu newStatus yapar. (1.3)
    Task<KycResultApplication> ApplyKycResultAsync(
        Guid applicationId, string newStatus, CancellationToken cancellationToken);
}

// ApplyKycResultAsync'in sonucu.
public enum KycResultApplication
{
    // Durum güncellendi (ilk kez geldi).
    Applied,
    // Başvuru zaten Submitted değil: bu sonuç daha önce uygulanmış (tekrar gelen mesaj).
    AlreadyApplied,
    // Böyle bir başvuru yok.
    NotFound,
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
    public async Task AddAsync(
        OnboardingApplication application,
        IReadOnlyList<OutboxMessage> outboxMessages,
        CancellationToken cancellationToken)
    {
        // Yeni satırları EF'in takip listesine ekle. Henüz veritabanına gitmedi.
        dbContext.Applications.Add(application);
        dbContext.OutboxMessages.AddRange(outboxMessages);

        // Takip edilen TÜM değişiklikleri TEK transaction'da veritabanına yaz:
        // "INSERT INTO applications ..." ve "INSERT INTO outbox_messages ...".
        // Biri başarısız olursa PostgreSQL ikisini birden geri alır. Böylece
        // "başvuru var ama notu yok" ya da "not var ama başvuru yok" durumu
        // OLUŞAMAZ. Outbox deseninin bütün sırrı bu tek satır.
        // Değerler komuta parametre olarak gider; SQL injection mümkün değildir.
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

    public async Task<KycResultApplication> ApplyKycResultAsync(
        Guid applicationId, string newStatus, CancellationToken cancellationToken)
    {
        // KOŞULLU GÜNCELLEME: tek bir SQL komutu.
        //   UPDATE applications SET status = @newStatus
        //   WHERE id = @id AND status = 'Submitted'
        //
        // Neden "önce oku, sonra değiştir, sonra kaydet" değil? Aynı sonuç iki
        // kez neredeyse aynı anda gelirse ikisi de "Submitted" okur ve ikisi de
        // günceller (race condition, 0.4'teki müşteri kaydına benzer). Koşul
        // veritabanının içinde, tek komutta kontrol edildiği için iki komuttan
        // yalnız BİRİ satırı günceller; öteki "0 satır etkilendi" alır.
        //
        // ExecuteUpdateAsync değişikliği EF'in takip listesine almadan doğrudan
        // veritabanında yapar ve etkilenen satır sayısını döner.
        var affected = await dbContext.Applications
            .Where(a => a.Id == applicationId && a.Status == ApplicationStatuses.Submitted)
            .ExecuteUpdateAsync(setters => setters.SetProperty(a => a.Status, newStatus), cancellationToken);

        if (affected == 1)
        {
            return KycResultApplication.Applied;
        }

        // Hiç satır güncellenmediyse iki ihtimal var: başvuru yok ya da zaten
        // Submitted değil (bu sonuç daha önce uygulanmış). Hangisi olduğunu
        // ayırt etmek için bir kez daha bakıyoruz.
        var exists = await dbContext.Applications.AnyAsync(a => a.Id == applicationId, cancellationToken);
        return exists ? KycResultApplication.AlreadyApplied : KycResultApplication.NotFound;
    }
}
