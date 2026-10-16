using Microsoft.EntityFrameworkCore;
// PostgresException ve hata kodları (Npgsql sürücüsü).
using Npgsql;
using YgzBank.Customer.Api.Persistence;

namespace YgzBank.Customer.Api.Customers;

// -----------------------------------------------------------------------------
// Müşteri deposu. Onboarding'deki IApplicationStore ile aynı desen.
// -----------------------------------------------------------------------------
public interface ICustomerStore
{
    // Müşteriyi kaydetmeyi dener. Aynı TCKN ile müşteri zaten varsa false döner.
    Task<bool> TryAddAsync(CustomerProfile customer, CancellationToken cancellationToken);

    Task<CustomerProfile?> FindAsync(Guid id, CancellationToken cancellationToken);
}

public sealed class EfCustomerStore(CustomerDbContext dbContext) : ICustomerStore
{
    public async Task<bool> TryAddAsync(CustomerProfile customer, CancellationToken cancellationToken)
    {
        dbContext.Customers.Add(customer);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        // Benzersizlik kuralı (unique index) ihlali: bu TCKN ile müşteri zaten var.
        //
        // Neden önce "var mı?" diye SELECT atıp sonra INSERT yapmıyoruz?
        // İki şube personeli aynı müşteriyi aynı anda kaydederse, ikisinin SELECT'i
        // de "yok" görür ve ikisi de INSERT yapar: çift kayıt (race condition).
        // Kuralı veritabanı uygular: aynı anda gelen iki INSERT'ten yalnız biri
        // geçer, öteki 23505 hata koduyla reddedilir. Biz de o hatayı yakalıyoruz.
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return false;
        }
    }

    public Task<CustomerProfile?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
}
