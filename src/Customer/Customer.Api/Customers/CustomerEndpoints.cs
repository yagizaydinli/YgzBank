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
    // 0.4'TE BİLEREK KORUMASIZ: Onboarding kapalıysa ya da yavaşsa bu uç da
    // hata verir ya da bekler. Zaman aşımı, yeniden deneme ve devre kesici 0.5'te.
    private static async Task<IResult> GetCustomerOverview(
        Guid id,
        ICustomerStore store,
        OnboardingClient onboardingClient,
        CancellationToken cancellationToken)
    {
        // 1) Önce kendi verimiz.
        var customer = await store.FindAsync(id, cancellationToken);
        if (customer is null)
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Müşteri bulunamadı.");
        }

        // 2) Sonra başka bir servise ağ üzerinden istek. Bu satır artık
        //    Customer'ın cevap süresini ve başarısını Onboarding'e bağlıyor:
        //    Onboarding'in bütün sorunları buraya taşınır.
        var applications = await onboardingClient.GetApplicationsByNationalIdAsync(customer.NationalId, cancellationToken);

        // 3) İki servisin verisini birleştirip dön.
        return Results.Ok(new CustomerOverviewResponse(CustomerResponse.From(customer), applications));
    }
}
