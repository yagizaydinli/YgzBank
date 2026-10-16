// RabbitMqPublisher ve KycCheckRequested bu namespace'te.
using YgzBank.Onboarding.Api.Messaging;

namespace YgzBank.Onboarding.Api.Applications;

// -----------------------------------------------------------------------------
// Başvuru endpoint'leri (Minimal API).
//
// Endpoint: bir HTTP metodu + adres ile çalışacak kodun eşleşmesi.
//   POST /api/v1/applications       -> yeni başvuru oluştur
//   GET  /api/v1/applications/{id}  -> başvuruyu getir
//
// Adresteki "v1": API sürümü. Mobil uygulamalar aylarca güncellenmeyebilir;
// ileride bozucu bir değişiklik gerekirse "v2" açılır, eski istemciler v1'le
// çalışmaya devam eder. İstemci yokken eklemek en ucuz zaman.
// -----------------------------------------------------------------------------
public static class ApplicationEndpoints
{
    // GET endpoint'ine verdiğimiz isim. POST cevabında yeni kaynağın adresini
    // (Location başlığı) üretirken bu isimle ona referans veriyoruz.
    private const string GetByIdRouteName = "GetApplicationById";

    // "this IEndpointRouteBuilder": extension metot. Program.cs'te
    // app.MapApplicationEndpoints() diye çağrılabilmesini sağlar.
    public static IEndpointRouteBuilder MapApplicationEndpoints(this IEndpointRouteBuilder app)
    {
        // Ortak ön eki olan endpoint'leri bir grupta topla.
        var group = app.MapGroup("/api/v1/applications");

        // POST /api/v1/applications -> CreateApplication metodu çalışır.
        group.MapPost("/", CreateApplication);

        // {id:guid}: adresteki değer Guid biçiminde değilse bu endpoint hiç
        // eşleşmez (404). Böylece "abc" gibi bir değer kodumuza ulaşmaz.
        group.MapGet("/{id:guid}", GetApplication).WithName(GetByIdRouteName);

        // POST /api/v1/applications/search -> TCKN'ye göre başvurular (0.4).
        // Okuma yapan bir işlem için POST kullanmamızın tek sebebi, TCKN'yi
        // adreste değil gövdede taşımak (bkz. SearchApplicationsRequest).
        group.MapPost("/search", SearchApplications);

        return app;
    }

    // Arama sonucunda dönecek en fazla başvuru sayısı.
    private const int SearchLimit = 50;

    // Bir TCKN'ye ait başvuruları döner. Customer servisinin Müşteri 360 ekranı
    // bu ucu çağırıyor.
    // GÜVENLİK NOTU: Bu uçta henüz kimlik doğrulama yok; TCKN bilen herkes
    // sorgulayabilir. Servisler arası kimlik doğrulama Aşama 3'te eklenecek.
    private static async Task<IResult> SearchApplications(
        SearchApplicationsRequest request,
        IApplicationStore store,
        CancellationToken cancellationToken)
    {
        // Gelen TCKN'yi de doğrula: geçersiz değerle veritabanına gitmeye gerek yok.
        var nationalId = request.NationalId?.Trim();
        if (!NationalIdValidator.IsValid(nationalId))
        {
            return Results.ValidationProblem(
                new Dictionary<string, string[]> { ["nationalId"] = ["Geçerli bir T.C. Kimlik Numarası girin."] },
                title: "İstek doğrulanamadı.");
        }

        var applications = await store.FindByNationalIdAsync(nationalId!, SearchLimit, cancellationToken);

        // Sonuç yoksa 404 değil, boş liste: "bu kişinin başvurusu yok" geçerli bir cevap.
        // Her başvuru yine maskelenmiş cevap biçimine çevrilir.
        return Results.Ok(applications.Select(ApplicationResponse.From));
    }

    // Yeni başvuru oluşturur.
    // Parametreleri ASP.NET Core doldurur:
    //   request                -> istek gövdesindeki JSON'dan
    //   store, loggerFactory   -> DI kapsayıcısından
    //   cancellationToken      -> isteğin kendisinden (istemci bağlantıyı keserse iptal olur)
    // "async Task<IResult>": metot veritabanını beklerken thread'i serbest bırakır.
    private static async Task<IResult> CreateApplication(
        CreateApplicationRequest request,
        IApplicationStore store,
        RabbitMqPublisher publisher,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        // 1) Doğrula. Hata varsa 400 + alan bazlı mesajlar (Problem Details).
        var errors = ApplicationValidator.Validate(request);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors, title: "İstek doğrulanamadı.");
        }

        // 2) İç modeli oluştur. Doğrulamadan geçtiği için alanlar null değil;
        //    "!" derleyiciye bunu söyler. Değerler normalize edilir: boşluklar
        //    kırpılır, e-posta küçük harfe çevrilir.
        var application = new OnboardingApplication(
            Id: Guid.NewGuid(),
            FirstName: request.FirstName!.Trim(),
            LastName: request.LastName!.Trim(),
            NationalId: request.NationalId!.Trim(),
            Email: request.Email!.Trim().ToLowerInvariant(),
            Phone: request.Phone!.Trim(),
            Channel: request.Channel!,
            Status: "Submitted",
            CreatedAt: DateTimeOffset.UtcNow);

        // 3) Kaydet. "await": INSERT bitene kadar bekle, ama thread'i meşgul etmeden.
        await store.AddAsync(application, cancellationToken);

        // 4) Logla. Yalnız kimlik ve kanal yazıyoruz; ad, TCKN, e-posta, telefon
        //    YOK. Loglar genelde birçok kişinin erişebildiği sistemlere gider;
        //    kişisel veri oraya girmemeli (KVKK).
        //    {ApplicationId} gibi yer tutucular "structured logging"dir: değer
        //    metne gömülmez, ayrı alan olarak saklanır ve sonradan aranabilir.
        var logger = loggerFactory.CreateLogger("Onboarding.Applications");
        logger.LogInformation(
            "Başvuru alındı. ApplicationId={ApplicationId} Channel={Channel}",
            application.Id,
            application.Channel);

        // 5) KYC kontrolünü İSTE (1.1). Compliance'ı HTTP ile çağırıp sonucu
        //    BEKLEMİYORUZ: nüfus sorgusu yavaş ve dış bir servise bağlı. Komutu
        //    kuyruğa bırakıyoruz; Compliance hazır olduğunda işleyecek. Müşteri
        //    "başvurunuz alındı" cevabını hemen alıyor.
        //
        //    BİLEREK BIRAKILAN SORUN (dual write): Yukarıda veritabanına yazdık,
        //    burada RabbitMQ'ya yazıyoruz. İki ayrı sisteme yazma TEK bir işlem
        //    değil. RabbitMQ şu an kapalıysa başvuru kaydedilmiş olur ama KYC
        //    komutu hiç gitmez; başvuru sonsuza dek "Submitted"ta kalır. Ters
        //    sıra da çözüm değil (mesaj gider ama kayıt başarısız olabilir).
        //    Rehberdeki denemede bunu göreceğiz; çözümü (transactional outbox)
        //    sonraki adımlarda.
        await publisher.PublishAsync(
            KycCheckRequested.Exchange,
            KycCheckRequested.RoutingKey,
            KycCheckRequested.MessageType,
            messageId: Guid.NewGuid(),
            new KycCheckRequested(
                application.Id,
                application.NationalId,
                application.FirstName,
                application.LastName,
                RequestedAt: DateTimeOffset.UtcNow),
            cancellationToken);

        // 6) 201 Created dön. Location başlığı yeni başvurunun adresini taşır
        //    (/api/v1/applications/{id}); istemci durumu oradan sorgulayabilir.
        return Results.CreatedAtRoute(
            GetByIdRouteName,
            new { id = application.Id },
            ApplicationResponse.From(application));
    }

    // Başvuruyu kimliğiyle getirir.
    private static async Task<IResult> GetApplication(
        Guid id,
        IApplicationStore store,
        CancellationToken cancellationToken)
    {
        var application = await store.FindAsync(id, cancellationToken);

        // Bulunamazsa 404. Results.Problem gövdeyi Problem Details biçiminde üretir.
        return application is null
            ? Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Başvuru bulunamadı.")
            : Results.Ok(ApplicationResponse.From(application));
    }
}
