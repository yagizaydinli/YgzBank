// EF Core'un temel tipleri (DbContext, DbSet, ModelBuilder).
using Microsoft.EntityFrameworkCore;
// Başvuru modeli bu namespace'te.
using YgzBank.Onboarding.Api.Applications;

namespace YgzBank.Onboarding.Api.Persistence;

// -----------------------------------------------------------------------------
// OnboardingDbContext: Onboarding servisinin veritabanıyla konuşan nesne.
//
// DbContext iki iş yapar:
//   1) Hangi C# tipinin hangi tabloya, hangi alanın hangi sütuna gideceğini
//      tarif eder (model). Migration'lar bu tariften üretilir.
//   2) Bir "iş birimi" (unit of work) gibi davranır: Add ile eklenenleri
//      aklında tutar, SaveChangesAsync çağrılınca hepsini TEK transaction'da yazar.
//
// "(DbContextOptions<...> options) : DbContext(options)": C# 12 primary
// constructor. Bağlantı ayarları (hangi veritabanı, hangi sürücü) dışarıdan,
// Program.cs'teki AddDbContext'ten gelir.
// -----------------------------------------------------------------------------
public sealed class OnboardingDbContext(DbContextOptions<OnboardingDbContext> options)
    : DbContext(options)
{
    // "applications" tablosuna karşılık gelen koleksiyon. Sorgular buradan
    // başlar: db.Applications.Where(...). "=> Set<...>()" her erişimde EF'ten
    // ilgili seti ister; ayrı bir alan tutmaya gerek kalmaz.
    public DbSet<OnboardingApplication> Applications => Set<OnboardingApplication>();

    // Modelin (tablo ve sütunların) ayrıntılı tarifi. EF bu metodu bir kez,
    // ilk kullanımda çalıştırır.
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OnboardingApplication>(entity =>
        {
            // Tablo adı. PostgreSQL'de küçük harf ve alt çizgi (snake_case)
            // gelenektir; büyük harfli adlar her sorguda tırnak ister.
            entity.ToTable("applications");

            // Birincil anahtar (primary key): her satırı benzersiz tanımlayan sütun.
            entity.HasKey(a => a.Id);

            // Id'yi biz üretiyoruz (Guid.NewGuid), veritabanı değil.
            entity.Property(a => a.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            // Uzunluk sınırları doğrulayıcıdaki kurallarla aynı. Veritabanı da
            // aynı kuralı uygular: biri doğrulamayı atlayan bir kod yazsa bile
            // 50 karakterden uzun ad tabloya giremez (katmanlı savunma).
            entity.Property(a => a.FirstName).HasColumnName("first_name").HasMaxLength(50).IsRequired();
            entity.Property(a => a.LastName).HasColumnName("last_name").HasMaxLength(50).IsRequired();

            // TCKN her zaman tam 11 karakter: sabit uzunluklu sütun (char(11)).
            entity.Property(a => a.NationalId).HasColumnName("national_id").HasMaxLength(11).IsFixedLength().IsRequired();

            entity.Property(a => a.Email).HasColumnName("email").HasMaxLength(254).IsRequired();
            entity.Property(a => a.Phone).HasColumnName("phone").HasMaxLength(10).IsRequired();
            entity.Property(a => a.Channel).HasColumnName("channel").HasMaxLength(10).IsRequired();
            entity.Property(a => a.Status).HasColumnName("status").HasMaxLength(20).IsRequired();

            // DateTimeOffset -> PostgreSQL "timestamp with time zone".
            entity.Property(a => a.CreatedAt).HasColumnName("created_at").IsRequired();

            // İndeks (0.4): TCKN'ye göre arama hızlı olsun. Kitabın sonundaki
            // dizin gibi: "şu TCKN hangi satırlarda?" sorusunu tabloyu baştan
            // sona okumadan cevaplar. Bedeli: her INSERT'te indeks de güncellenir.
            // Benzersiz (unique) DEĞİL: aynı kişinin birden çok başvurusu olabilir.
            entity.HasIndex(a => a.NationalId).HasDatabaseName("ix_applications_national_id");
        });
    }
}
