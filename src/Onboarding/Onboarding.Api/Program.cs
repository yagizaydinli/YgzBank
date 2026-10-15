// =============================================================================
// Onboarding servisi - giriş noktası
// -----------------------------------------------------------------------------
// Bu dosya uygulamanın başladığı yerdir. İki aşaması var:
//   1) builder: uygulamanın kullanacağı servisleri kaydet (Dependency Injection)
//   2) app:     gelen HTTP isteğinin geçeceği ara katmanları (middleware) ve
//               endpoint'leri sırayla tanımla, sonra sunucuyu başlat.
// =============================================================================

// Başvuru ile ilgili sınıflar (endpoint'ler, depo) bu namespace'te.
using YgzBank.Onboarding.Api.Applications;

// WebApplication.CreateBuilder: yapılandırmayı (appsettings.json, ortam
// değişkenleri, komut satırı argümanları), logging'i ve DI kapsayıcısını hazırlar.
var builder = WebApplication.CreateBuilder(args);

// Problem Details (RFC 9457): hata cevaplarını standart bir JSON biçiminde
// üretir ({ "type", "title", "status", "detail", "traceId" ... }). İstemci her
// hatada aynı biçimi görür; stack trace gibi iç bilgiler dışarı sızmaz.
builder.Services.AddProblemDetails();

// Başvuru deposunu DI kapsayıcısına kaydet.
// - Arayüz (IApplicationStore) isteyen herkese InMemoryApplicationStore verilir.
// - Singleton: uygulama boyunca TEK bir örnek yaşar. Bellekteki veri isteğe göre
//   sıfırlanmasın diye böyle; aksi hâlde her istek boş bir depo görürdü.
// 0.3'te bu satırı PostgreSQL kullanan bir depoyla değiştireceğiz; arayüz
// sayesinde endpoint kodu hiç değişmeyecek.
builder.Services.AddSingleton<IApplicationStore, InMemoryApplicationStore>();

// Servis kayıtları bitti; uygulamayı oluştur.
var app = builder.Build();

// Beklenmeyen bir exception olursa yakala ve Problem Details formatında,
// iç ayrıntı içermeyen bir 500 cevabı üret. Middleware sırası önemlidir:
// bu satır en başta olmalı ki sonraki her şeydeki hataları yakalayabilsin.
app.UseExceptionHandler();

// Gövdesi olmayan hata cevaplarına (ör. bilinmeyen adres için 404, bozuk JSON
// için 400) da Problem Details gövdesi ekler. İstemci hep aynı biçimi görür.
app.UseStatusCodePages();

// Sağlık kontrolü adresi. Docker, ileride load balancer ya da Kubernetes bu
// adrese bakarak "servis ayakta mı" diye anlar. İçinde hassas bilgi olmamalı.
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

// Başvuru endpoint'lerini ekle (ApplicationEndpoints.cs içinde tanımlı).
app.MapApplicationEndpoints();

// Sunucuyu başlat ve istekleri dinlemeye başla. Uygulama kapanana kadar
// bu satırdan dönülmez.
app.Run();
