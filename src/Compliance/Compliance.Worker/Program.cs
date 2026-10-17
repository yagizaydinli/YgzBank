// =============================================================================
// Compliance servisi - giriş noktası (1.1)
// -----------------------------------------------------------------------------
// Web uygulaması değil, "Generic Host": DI, yapılandırma ve logging var ama
// HTTP sunucusu yok. İşi BackgroundService'ler yapar.
// =============================================================================
using YgzBank.Compliance.Worker.Kyc;

// Yapılandırma (appsettings.json + ortam değişkenleri), DI ve logging'i hazırla.
var builder = Host.CreateApplicationBuilder(args);

// User secrets'ı AÇIKÇA yükle (yalnız Development).
// Normalde .NET bunu Development'ta kendiliğinden yapar. Ama VS Code ile
// debug ederken yüklenmediği görüldü: süreç Development'taydı, parola
// user secrets'ta duruyordu ve yine de bulunamadı (aynı DLL terminalden
// sorunsuz çalışıyordu). Otomatik davranışa güvenmek yerine açıkça
// yüklüyoruz; kim başlatırsa başlatsın aynı sonucu verir.
// optional: true -> secrets dosyası yoksa hata verme (ör. başka bir makinede).
// Production'da (Docker) bu satır çalışmaz; parolalar ortam değişkeninden gelir.
if (builder.Environment.IsDevelopment())
{
    builder.Configuration.AddUserSecrets<Program>(optional: true);
}

// Taklit nüfus sorgusu. Durum tutmadığı için tek örnek yeterli.
builder.Services.AddSingleton<KycVerifier>();

// Kuyruğu dinleyen arka plan işi. Host açılınca başlar, kapanınca durur.
builder.Services.AddHostedService<KycCheckConsumer>();

// Uygulamayı oluştur ve kapanana kadar çalıştır.
builder.Build().Run();
