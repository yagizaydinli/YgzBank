using Microsoft.EntityFrameworkCore;
// IDesignTimeDbContextFactory arayüzü bu namespace'te.
using Microsoft.EntityFrameworkCore.Design;

namespace YgzBank.Onboarding.Api.Persistence;

// -----------------------------------------------------------------------------
// Tasarım zamanı (design-time) DbContext fabrikası.
//
// "dotnet ef migrations add" ve migration bundle, uygulama ÇALIŞMIYORKEN bir
// DbContext'e ihtiyaç duyar. Bu sınıf olmasaydı EF, Program.cs'i çalıştırıp
// web sunucusunu ayağa kaldırarak DbContext'i bulmaya çalışırdı. Fabrika ile
// bu iş doğrudan ve öngörülebilir oluyor.
//
// Uygulama çalışırken bu sınıf KULLANILMAZ; o zaman Program.cs'teki
// AddDbContext devrededir.
// -----------------------------------------------------------------------------
public sealed class OnboardingDbContextFactory : IDesignTimeDbContextFactory<OnboardingDbContext>
{
    public OnboardingDbContext CreateDbContext(string[] args)
    {
        // Migrator container'ında bağlantı cümlesi ortam değişkeninden gelir
        // (compose'taki ConnectionStrings__Onboarding).
        // "migrations add" ise veritabanına hiç bağlanmaz, yalnız modeli okur;
        // o durumda bağlantı kurulmayacak, parolasız bir yer tutucu yeterli.
        // Parolayı koda yazmıyoruz.
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__Onboarding")
            ?? "Host=localhost;Database=onboarding";

        // Npgsql sürücüsüyle çalışan seçenekleri hazırla ve context'i oluştur.
        var options = new DbContextOptionsBuilder<OnboardingDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new OnboardingDbContext(options);
    }
}
