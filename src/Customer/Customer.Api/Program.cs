// =============================================================================
// Customer servisi - giriş noktası
// -----------------------------------------------------------------------------
// Yapı Onboarding'in Program.cs'i ile aynı; satır satır açıklaması orada.
// Burada yalnız YENİ olan kısımlar açıklanıyor: başka bir servisi çağıran
// HTTP istemcisi ve readiness kontrolüne neyin girmemesi gerektiği.
// =============================================================================
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using YgzBank.Customer.Api.Customers;
using YgzBank.Customer.Api.Onboarding;
using YgzBank.Customer.Api.Persistence;

var builder = WebApplication.CreateBuilder(args);

// User secrets'ı açıkça yükle (yalnız Development). Gerekçe Onboarding'in Program.cs'inde.
if (builder.Environment.IsDevelopment())
{
    builder.Configuration.AddUserSecrets<Program>(optional: true);
}

builder.Services.AddProblemDetails();

// Kendi veritabanımız.
var connectionString = builder.Configuration.GetConnectionString("Customer")
    ?? throw new InvalidOperationException(
        $"ConnectionStrings:Customer yapılandırılmamış (ortam: {builder.Environment.EnvironmentName}). " +
        "Docker'da: ConnectionStrings__Customer (docker-compose.yml). " +
        "Yerelde: ortam Development olmalı (user secrets yalnız orada okunur) ve scripts/dev-secrets.ps1 çalıştırılmış olmalı.");

builder.Services.AddDbContext<CustomerDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddScoped<ICustomerStore, EfCustomerStore>();

// Onboarding servisinin adresi. Docker'da "http://onboarding:8080": compose
// ağında servis adı DNS adıdır, port container'ın İÇ portu (8080), bilgisayara
// açtığımız 5101 değil. Adres koda gömülmez; ortam değiştikçe (test, üretim)
// yapılandırmadan değişir.
var onboardingBaseUrl = builder.Configuration["Services:Onboarding:BaseUrl"]
    ?? throw new InvalidOperationException(
        $"Services:Onboarding:BaseUrl yapılandırılmamış (ortam: {builder.Environment.EnvironmentName}). " +
        "Docker'da: Services__Onboarding__BaseUrl (docker-compose.yml). Yerelde: .vscode/launch.json içindeki env.");

// Typed HttpClient kaydı: OnboardingClient isteyen herkese, taban adresi
// ayarlanmış ve IHttpClientFactory'nin yönettiği bir HttpClient verilir.
//
// 0.4'te bu çağrı korumasızdı: donmuş Onboarding'i 100 saniye (HttpClient'ın
// varsayılan zaman aşımı) bekledik. 0.5'te dayanıklılık hattı eklendi
// (OnboardingResilience.cs): toplam 3 sn zaman aşımı, yeniden deneme, devre
// kesici, deneme başına 1 sn. HttpClient'ın 100 sn'lik kendi zaman aşımı en
// dışta yedek olarak duruyor; hattın 3 sn'si ondan önce devreye girer.
builder.Services.AddHttpClient<OnboardingClient>(client =>
    {
        client.BaseAddress = new Uri(onboardingBaseUrl);
    })
    .AddOnboardingResilience();

// Readiness yalnız KENDİ veritabanımıza bakıyor, Onboarding'e BAKMIYOR.
// Neden? Onboarding kapanınca Customer "hazır değil" deseydi, load balancer
// Customer'a da trafik göndermeyi keserdi. Oysa Customer'ın çoğu işi
// (müşteri kaydı, müşteri kartı) Onboarding'siz yapılabiliyor. Bir servisin
// arızası readiness üzerinden ötekini de devre dışı bırakırdı: zincirleme arıza.
builder.Services.AddHealthChecks()
    .AddDbContextCheck<CustomerDbContext>(name: "database", tags: ["ready"]);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

app.MapCustomerEndpoints();

app.Run();
