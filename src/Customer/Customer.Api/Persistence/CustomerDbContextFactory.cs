using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace YgzBank.Customer.Api.Persistence;

// Tasarım zamanı fabrikası: "dotnet ef" ve migration bundle için.
// Açıklamalı örnek: Onboarding'deki OnboardingDbContextFactory.
public sealed class CustomerDbContextFactory : IDesignTimeDbContextFactory<CustomerDbContext>
{
    public CustomerDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__Customer")
            ?? "Host=localhost;Database=customer";

        var options = new DbContextOptionsBuilder<CustomerDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new CustomerDbContext(options);
    }
}
