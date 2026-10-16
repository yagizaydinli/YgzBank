using Microsoft.EntityFrameworkCore;
using YgzBank.Customer.Api.Customers;

namespace YgzBank.Customer.Api.Persistence;

// -----------------------------------------------------------------------------
// Customer servisinin veritabanı bağlamı. Açıklamalı örnek: Onboarding'deki
// OnboardingDbContext. Burada yalnız farklı olan kısımlar açıklanıyor.
// -----------------------------------------------------------------------------
public sealed class CustomerDbContext(DbContextOptions<CustomerDbContext> options)
    : DbContext(options)
{
    public DbSet<CustomerProfile> Customers => Set<CustomerProfile>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CustomerProfile>(entity =>
        {
            entity.ToTable("customers");
            entity.HasKey(c => c.Id);
            entity.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(c => c.NationalId).HasColumnName("national_id").HasMaxLength(11).IsFixedLength().IsRequired();
            entity.Property(c => c.FirstName).HasColumnName("first_name").HasMaxLength(50).IsRequired();
            entity.Property(c => c.LastName).HasColumnName("last_name").HasMaxLength(50).IsRequired();
            entity.Property(c => c.CreatedAt).HasColumnName("created_at").IsRequired();

            // BENZERSİZ indeks: aynı TCKN ile ikinci bir müşteri kaydı olamaz.
            // Onboarding'deki indeksten farkı IsUnique(): orada bir kişinin çok
            // başvurusu olabilir, burada bir kişinin tek müşteri kaydı olur.
            // Bu kural uygulamada değil veritabanında; aynı anda gelen iki
            // kayıt isteğinde bile ancak biri geçer (EfCustomerStore'a bkz.).
            entity.HasIndex(c => c.NationalId).IsUnique().HasDatabaseName("ux_customers_national_id");
        });
    }
}
