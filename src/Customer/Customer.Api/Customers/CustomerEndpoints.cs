// Devre kesicinin fırlattığı BrokenCircuitException.
using Polly.CircuitBreaker;
// Zaman aşımının fırlattığı TimeoutRejectedException.
using Polly.Timeout;
using YgzBank.Customer.Api.Onboarding;

namespace YgzBank.Customer.Api.Customers;

// -----------------------------------------------------------------------------
// Müşteri endpoint'leri.
//   POST /api/v1/customers                 -> müşteri kaydı oluştur
//   GET  /api/v1/customers/{id}            -> müşteri kartı (yalnız kendi verisi)
//   GET  /api/v1/customers/{id}/overview   -> Müşteri 360 (kendi verisi + Onboarding)
// -----------------------------------------------------------------------------
public static class CustomerEndpoints
{
    private const string GetByIdRouteName = "GetCustomerById";

    public static IEndpointRouteBuilder MapCustomerEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/customers");

        group.MapPost("/", CreateCustomer);
        group.MapGet("/{id:guid}", GetCustomer).WithName(GetByIdRouteName);
        group.MapGet("/{id:guid}/overview", GetCustomerOverview);

        return app;
    }

    private static async Task<IResult> CreateCustomer(
        CreateCustomerRequest request,
        ICustomerStore store,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var errors = CustomerValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors, title: "İstek doğrulanamadı.");
        }

        var customer = new CustomerProfile(
            Id: Guid.NewGuid(),
            NationalId: request.NationalId!.Trim(),
            FirstName: request.FirstName!.Trim(),
            LastName: request.LastName!.Trim(),
            CreatedAt: DateTimeOffset.UtcNow);

        // Aynı TCKN ile müşteri varsa 409 Conflict: istek geçerli ama mevcut
        // durumla çelişiyor. Mesajda TCKN'yi tekrar etmiyoruz.
        if (!await store.TryAddAsync(customer, cancellationToken))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Bu T.C. Kimlik Numarası ile kayıtlı bir müşteri zaten var.");
        }

        loggerFactory.CreateLogger("Customer.Customers")
            .LogInformation("Müşteri oluşturuldu. CustomerId={CustomerId}", customer.Id);

        return Results.CreatedAtRoute(GetByIdRouteName, new { id = customer.Id }, CustomerResponse.From(customer));
    }

    // Yalnız Customer'ın kendi verisi. Onboarding kapalı olsa da çalışır.
    private static async Task<IResult> GetCustomer(Guid id, ICustomerStore store, CancellationToken cancellationToken)
    {
        var customer = await store.FindAsync(id, cancellationToken);
        return customer is null
            ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Müşteri bulunamadı.")
            : Results.Ok(CustomerResponse.From(customer));
    }

    // Müşteri 360: kendi veritabanımızdan müşteri + Onboarding'den başvurular.
    //
    // 0.4'te korumasızdı: Onboarding kapalıyken 4 sn, donmuşken 100 sn sonra 500.
    // 0.5'te iki koruma var:
    //   - HttpClient'taki dayanıklılık hattı (OnboardingResilience.cs) en fazla
    //     3 sn bekletir ve sürekli hata varsa devreyi açar.
    //   - Bu metot, hat da başarısız olursa ekranı çökertmek yerine müşteri
    //     bilgisini "başvurular şu an gösterilemiyor" notuyla döner.
    private static async Task<IResult> GetCustomerOverview(
        Guid id,
        ICustomerStore store,
        OnboardingClient onboardingClient,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        // 1) Önce kendi verimiz. Bu kısım Onboarding'den bağımsız.
        var customer = await store.FindAsync(id, cancellationToken);
        if (customer is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Müşteri bulunamadı.");
        }

        // 2) Onboarding'den başvurular. Ulaşılamazsa null: "bilmiyoruz".
        IReadOnlyList<ApplicationSummary>? applications;
        try
        {
            applications = await onboardingClient.GetApplicationsByNationalIdAsync(customer.NationalId, cancellationToken);
        }
        // Yalnız "Onboarding'e şu an ulaşılamıyor" anlamına gelen hataları yakala:
        //  - BrokenCircuitException: devre açık, istek hiç gönderilmedi.
        //  - TimeoutRejectedException: zaman aşımı doldu.
        //  - HttpRequestException (bağlantı hatası ya da 5xx): denemeler tükendi.
        // 4xx hatalarını YAKALAMIYORUZ: Onboarding "isteğin yanlış" diyorsa bu
        // bizim kodumuzdaki bir hatadır; sessizce "gösterilemiyor" demek hatayı
        // gizlerdi. O durumda 500 dönsün ve logda görünsün.
        catch (Exception ex) when (
            ex is BrokenCircuitException or TimeoutRejectedException
            || ex is HttpRequestException { StatusCode: null or >= System.Net.HttpStatusCode.InternalServerError })
        {
            // İstemci (kullanıcı) bağlantıyı kendisi kestiyse bu bir Onboarding
            // sorunu değil; normal iptal akışı devam etsin.
            cancellationToken.ThrowIfCancellationRequested();

            // Hatanın TÜRÜNÜ logla; TCKN'yi değil. Uyarı seviyesi: servis
            // çalışıyor ama bir bağımlılığı sorunlu.
            loggerFactory.CreateLogger("Customer.Overview").LogWarning(
                "Onboarding'e ulaşılamadı, Müşteri 360 kısmi döndü. CustomerId={CustomerId} Neden={Reason}",
                customer.Id,
                ex.GetType().Name);

            applications = null;
        }

        // 3) İki servisin verisini birleştirip dön. Kısmi olsa da 200: müşteri
        //    bilgisi doğru ve eksik kısım cevapta açıkça belirtiliyor.
        return Results.Ok(new CustomerOverviewResponse(
            CustomerResponse.From(customer),
            applications,
            ApplicationsAvailable: applications is not null));
    }
}
