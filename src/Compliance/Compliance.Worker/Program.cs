// =============================================================================
// Compliance servisi - giriş noktası (1.1)
// -----------------------------------------------------------------------------
// Web uygulaması değil, "Generic Host": DI, yapılandırma ve logging var ama
// HTTP sunucusu yok. İşi BackgroundService'ler yapar.
// =============================================================================
using YgzBank.Compliance.Worker.Kyc;

// Yapılandırma (appsettings.json + ortam değişkenleri), DI ve logging'i hazırla.
var builder = Host.CreateApplicationBuilder(args);

// Taklit nüfus sorgusu. Durum tutmadığı için tek örnek yeterli.
builder.Services.AddSingleton<KycVerifier>();

// Kuyruğu dinleyen arka plan işi. Host açılınca başlar, kapanınca durur.
builder.Services.AddHostedService<KycCheckConsumer>();

// Uygulamayı oluştur ve kapanana kadar çalıştır.
builder.Build().Run();
