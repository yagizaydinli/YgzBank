// =============================================================================
// Onboarding servisi - giriş noktası
// -----------------------------------------------------------------------------
// Bu dosya uygulamanın başladığı yerdir. İki aşaması var:
//   1) builder: uygulamanın kullanacağı servisleri kaydet (Dependency Injection)
//   2) app:     gelen HTTP isteğinin geçeceği ara katmanları (middleware) ve
//               endpoint'leri sırayla tanımla, sonra sunucuyu başlat.
// =============================================================================

// Sağlık kontrolü cevabını yazmak için gereken tipler.
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
// UseNpgsql metodu için.
using Microsoft.EntityFrameworkCore;
// Başvuru ile ilgili sınıflar (endpoint'ler, depo) bu namespace'te.
using YgzBank.Onboarding.Api.Applications;
// RabbitMqPublisher ve OutboxRelay bu namespace'te.
using YgzBank.Onboarding.Api.Messaging;
// Veritabanı bağlamı (OnboardingDbContext) bu namespace'te.
using YgzBank.Onboarding.Api.Persistence;

// WebApplication.CreateBuilder: yapılandırmayı (appsettings.json, ortam
// değişkenleri, komut satırı argümanları), logging'i ve DI kapsayıcısını hazırlar.
var builder = WebApplication.CreateBuilder(args);

// User secrets'ı AÇIKÇA yükle (yalnız Development; VS Code ile yerel debug).
// .NET normalde bunu Development'ta kendiliğinden yapar, ama VS Code ile debug
// ederken Compliance'ta yüklenmediği görüldü (docs/DEBUG.md). Otomatik
// davranışa güvenmiyoruz. Sona eklendiği için aynı anahtar ortam
// değişkeninde de varsa secrets kazanır; ikisinde ortak anahtar yok.
// Production'da (Docker) çalışmaz; parolalar ortam değişkeninden gelir.
if (builder.Environment.IsDevelopment())
{
    builder.Configuration.AddUserSecrets<Program>(optional: true);
}

// Problem Details (RFC 9457): hata cevaplarını standart bir JSON biçiminde
// üretir ({ "type", "title", "status", "detail", "traceId" ... }). İstemci her
// hatada aynı biçimi görür; stack trace gibi iç bilgiler dışarı sızmaz.
builder.Services.AddProblemDetails();

// Bağlantı cümlesini yapılandırmadan oku (ConnectionStrings:Onboarding).
// Docker'da ortam değişkeninden (ConnectionStrings__Onboarding) gelir; parola
// koda ya da appsettings.json'a yazılmaz.
// Yoksa uygulama hemen, anlaşılır bir mesajla çöker (fail fast). Bağlantısız
// açılıp ilk istekte gizemli bir hata vermesinden iyidir.
var connectionString = builder.Configuration.GetConnectionString("Onboarding")
    ?? throw new InvalidOperationException(
        $"ConnectionStrings:Onboarding yapılandırılmamış (ortam: {builder.Environment.EnvironmentName}). " +
        "Docker'da: ConnectionStrings__Onboarding ortam değişkeni (docker-compose.yml). " +
        "Yerelde: ortam Development olmalı (user secrets yalnız orada okunur) ve scripts/dev-secrets.ps1 çalıştırılmış olmalı.");

// DbContext'i DI'a kaydet. Varsayılan ömrü Scoped: her HTTP isteği kendi
// DbContext'ini alır, istek bitince atılır. UseNpgsql: PostgreSQL sürücüsü.
builder.Services.AddDbContext<OnboardingDbContext>(options => options.UseNpgsql(connectionString));

// Başvuru deposunu DI'a kaydet.
// 0.2'de Singleton bir bellek deposuydu (veri nesnenin içindeydi). Artık veri
// veritabanında; depo yalnız oraya giden bir kapı. Scoped: DbContext ile aynı
// ömür. Endpoint'ler yalnız IApplicationStore'u bildiği için bu değişiklikten
// etkilenmedi (yalnız asenkron hâle geldiler).
builder.Services.AddScoped<IApplicationStore, EfApplicationStore>();

// RabbitMQ'ya mesaj bırakan sınıf (1.1). Singleton: içindeki bağlantı pahalı,
// uygulama boyunca tek bağlantı açık tutulur. Uygulama kapanırken DI kapsayıcısı
// DisposeAsync'i çağırır ve bağlantı düzgünce kapanır.
builder.Services.AddSingleton<RabbitMqPublisher>();

// Giden kutusu görevlisi (1.2): outbox_messages tablosundaki gönderilmemiş
// notları her saniye RabbitMQ'ya taşır. Uygulama açılınca başlar, kapanınca durur.
// Endpoint artık RabbitMQ'yu hiç çağırmıyor; RabbitMqPublisher'ı yalnız bu görevli kullanıyor.
builder.Services.AddHostedService<OutboxRelay>();

// KYC sonuç görevlisi (1.3): onboarding.kyc-result kuyruğundan Compliance'ın
// sonuçlarını alır ve başvurunun durumunu günceller (Submitted -> KycPassed / KycRejected).
builder.Services.AddHostedService<KycResultConsumer>();

// Sağlık kontrolleri. "ready" etiketli kontrol, veritabanına basit bir sorgu
// atar. Liveness/readiness ayrımı aşağıda, endpoint'lerde açıklanıyor.
builder.Services.AddHealthChecks()
    .AddDbContextCheck<OnboardingDbContext>(name: "database", tags: ["ready"]);

// Servis kayıtları bitti; uygulamayı oluştur.
var app = builder.Build();

// Beklenmeyen bir exception olursa yakala ve Problem Details formatında,
// iç ayrıntı içermeyen bir 500 cevabı üret. Middleware sırası önemlidir:
// bu satır en başta olmalı ki sonraki her şeydeki hataları yakalayabilsin.
app.UseExceptionHandler();

// Gövdesi olmayan hata cevaplarına (ör. bilinmeyen adres için 404, bozuk JSON
// için 400) da Problem Details gövdesi ekler. İstemci hep aynı biçimi görür.
app.UseStatusCodePages();

// Sağlık kontrolü İKİ ayrı soru:
//
// /health/live (liveness): "Süreç yaşıyor mu?" Hiçbir kontrol çalıştırmaz
//   (Predicate = _ => false), süreç cevap verebiliyorsa 200 döner. Başarısızsa
//   doğru tepki container'ı YENİDEN BAŞLATMAKTIR.
//
// /health/ready (readiness): "İstek almaya hazır mı?" Veritabanına ulaşıyor mu
//   diye bakar. Başarısızsa doğru tepki yeniden başlatmak DEĞİL, bu kopyaya
//   istek göndermeyi geçici olarak kesmektir. Veritabanı kısa süre giderse
//   servisi yeniden başlatmak hiçbir şeyi düzeltmez, yalnız yükü artırır.
//
// Cevap yalnız "Healthy"/"Unhealthy" metnidir; hata ayrıntısı, bağlantı
// cümlesi gibi bilgiler dışarı verilmez.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

// Başvuru endpoint'lerini ekle (ApplicationEndpoints.cs içinde tanımlı).
app.MapApplicationEndpoints();

// Sunucuyu başlat ve istekleri dinlemeye başla. Uygulama kapanana kadar
// bu satırdan dönülmez.
app.Run();
