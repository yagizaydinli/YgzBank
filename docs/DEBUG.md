# VS Code ile debug

Kodu okumak yerine **çalışırken adım adım izlemek** için. Bir servisi Docker'dan çıkarıp VS Code'da breakpoint'lerle çalıştırırsın; geri kalan her şey (PostgreSQL, RabbitMQ, diğer servisler) Docker'da kalır.

```
Docker'da kalır:   PostgreSQL · RabbitMQ · Customer · Compliance
VS Code'da (F5):   Onboarding   ← breakpoint'ler burada
```

## Bir kerelik hazırlık

1. **VS Code'da `D:\Projects\YgzBank` klasörünü aç.** (`D:\Projects` değil; debug ayarları `YgzBank\.vscode` içinde.)
2. Sağ altta önerilen eklentileri kur: **C# Dev Kit** (debugger) ve **REST Client** (`.http` dosyaları).
3. Ortamın ayakta olduğundan emin ol:
   ```powershell
   docker compose up -d
   ```
4. Parolaları user secrets'a yaz (`.env`'den okur, ekrana parola basmaz):
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts\dev-secrets.ps1
   ```
   `.env`'de bir parolayı değiştirirsen bunu tekrar çalıştır.

### User secrets nedir?

IDE'de çalışan servis de veritabanı ve RabbitMQ parolalarına ihtiyaç duyar. Bunları `launchSettings.json` ya da `appsettings.json`'a yazsaydık git'e girerdi. User secrets, parolaları bilgisayarındaki ayrı bir klasörde (`%APPDATA%\Microsoft\UserSecrets\<id>`) tutar; depoya ve Docker image'ına girmez. ASP.NET Core **Development** ortamında bu klasörü otomatik okur.

Hangi anahtarların ayarlı olduğunu görmek için (değerleri de gösterir, ekran paylaşırken dikkat):
```powershell
dotnet user-secrets list --project src/Onboarding/Onboarding.Api
```

## Her debug oturumunda

1. Debug edeceğin servisin container'ını durdur, yoksa aynı portu kullanırlar:
   ```powershell
   docker compose stop onboarding
   ```
2. VS Code'da **Run and Debug** paneli (`Ctrl+Shift+D`) → üstteki listeden **Onboarding (debug)** → **F5**.
3. **Debug Console**'da `Now listening on: http://localhost:5101` ve `Kuyruk dinleniyor` satırlarını gör.
4. İşin bitince **Shift+F5** ile durdur ve container'ı geri aç:
   ```powershell
   docker compose start onboarding
   ```

| Seçenek | Önce durdur | Not |
|---|---|---|
| Onboarding (debug) | `onboarding` | localhost:5101 |
| Customer (debug) | `customer` | localhost:5102; Onboarding'e localhost:5101'den ulaşır (Docker'daki ya da VS Code'daki, fark etmez) |
| Compliance (debug) | `compliance` | Durdurmazsan iki işçi aynı kuyruğu paylaşır, notların yarısı Docker'dakine gider |
| **Başvuru + KYC** | `onboarding` ve `compliance` | İkisi birlikte; bir başvurunun yolculuğunu baştan sona izlemek için |

## İlk tur: bir başvurunun yolculuğu

**Başvuru + KYC** seçeneğini başlat (önce `docker compose stop onboarding compliance`) ve şu satırlara breakpoint koy (satırın solundaki boşluğa tıkla, kırmızı nokta çıkar):

| # | Dosya | Nerede | Ne göreceksin |
|---|---|---|---|
| 1 | `Onboarding.Api/Applications/ApplicationEndpoints.cs` | `CreateApplication` içinde `var errors = ApplicationValidator.Validate(request);` | Gelen istek: `request`'in alanları |
| 2 | aynı dosya | `await store.AddAsync(application, [kycCommand], ...)` | Başvuru ve not birlikte kaydedilmek üzere; `kycCommand.Payload`'a bak |
| 3 | `Onboarding.Api/Messaging/OutboxRelay.cs` | `await publisher.PublishRawAsync(...)` | Görevli notu çekmeceden aldı, kutuya bırakmak üzere |
| 4 | `Compliance.Worker/Kyc/KycCheckConsumer.cs` | `var outcome = await verifier.VerifyAsync(request, stoppingToken);` | Not kontrol odasına ulaştı; `delivery.Redelivered`'a bak |
| 5 | `Onboarding.Api/Messaging/KycResultConsumer.cs` | `var outcome = await store.ApplyKycResultAsync(...)` | Sonuç geri geldi; adım atınca (`F10`) `Applied` dönecek |

Sonra `src/Onboarding/Onboarding.Api/Onboarding.http` dosyasında "Geçerli başvuru" isteğinin üstündeki **Send Request**'e tıkla.

Klavye:

| Tuş | Ne yapar |
|---|---|
| `F5` | Bir sonraki breakpoint'e kadar devam et |
| `F10` | Bu satırı çalıştır, bir sonrakine geç (metodun içine girme) |
| `F11` | Metodun içine gir |
| `Shift+F11` | Metottan çık |

Sol paneldeki **Variables** bölümünde o anki değişkenleri, **Call Stack**'te bu noktaya hangi çağrılarla gelindiğini görürsün. Bir değişkenin üstüne fareyle gelmek de değerini gösterir.

### Deneme önerileri

- **Breakpoint'te bekle, sonra devam et.** 2 numarada beklerken `docker compose stop rabbitmq` yap, devam et: başvuru yine `201` alır (outbox). 3 numara ancak RabbitMQ'yu açınca tetiklenir.
- **Tekrar gelen sonucu yakala.** 5 numaradayken RabbitMQ arayüzünden aynı sonucu bir kez daha gönder (bkz. öğrenme rehberi 1.3 "Dene"). İkinci seferde `F10` ile `AlreadyApplied` döndüğünü gör.
- **Çökme sonrası tekrar teslim.** 4 numarada beklerken Compliance'ı `Shift+F5` ile durdur, tekrar başlat: aynı not `delivery.Redelivered = true` ile tekrar gelir.

## Docker'dakinden farkları

| | Docker | VS Code |
|---|---|---|
| Ortam | `Production` | `Development` |
| Hata sayfası | Ayrıntısız 500 | Ayrıntılı (stack trace). **Yalnız yerelde** |
| Parolalar | `.env` → ortam değişkenleri | user secrets |
| Adresler | Servis adları (`postgres`, `rabbitmq`, `onboarding:8080`) | `localhost` |
| Ayarların kaynağı | `docker-compose.yml` | VS Code: `.vscode/launch.json` (`env`) + user secrets · `dotnet run`: `Properties/launchSettings.json` + user secrets |

İki yerde aynı ayarlar var, ikisi de güncel tutulmalı:
- **`.vscode/launch.json`**: F5 bunu kullanır. İlk sürümde buradan `launchSettings.json`'daki profile bağlanıyorduk; VS Code'un C# debugger'ı profili uygulamadı, servis `Production` ortamında açıldı ve user secrets okunmadı (`ConnectionStrings:Onboarding yapılandırılmamış` hatası). Artık ayarlar doğrudan `env` içinde.
- **`Properties/launchSettings.json`**: terminalden `dotnet run` bunu kullanır. Bu dosyaya **yorum yazılamıyor**: `dotnet run` yorum satırı görünce profili hiç uygulamıyor. Açıklamalar bu yüzden burada.

## SQL'i görmek

EF Core'un çalıştırdığı SQL komutları varsayılan olarak loglanmıyor, çünkü OutboxRelay her saniye sorgu attığı için Debug Console bu satırlarla doluyor. Görmek istersen `Onboarding.Api/appsettings.json` içinde şu satırı geçici olarak `Information` yap:

```json
"Microsoft.EntityFrameworkCore.Database.Command": "Warning"
```

Loglarda parametre değerleri `?` olarak görünür. EF Core, TCKN gibi değerleri varsayılan olarak loga yazmaz.

## Sorun giderme

| Belirti | Neden | Çözüm |
|---|---|---|
| `address already in use` / port 5101 dolu | Container hâlâ çalışıyor | `docker compose stop onboarding` |
| `ConnectionStrings:Onboarding yapılandırılmamış` | User secrets boş, ya da servis `Development` dışında açıldı (user secrets yalnız Development'ta okunur) | `scripts\dev-secrets.ps1`; Debug Console'da `Hosting environment: Development` yazdığını kontrol et. Yazmıyorsa `.vscode/launch.json`'daki `env` bölümüne bak |
| `RabbitMq:Password yapılandırılmamış (ortam: Development)` | VS Code'un başlattığı süreçte user secrets kendiliğinden yüklenmedi (terminalden aynı DLL çalışıyordu) | Servisler artık `Program.cs`'te Development'ta user secrets'ı **açıkça** yüklüyor. Hâlâ görürsen mesajın sonundaki "Yüklü ayar kaynakları" listesinde `secrets.json` var mı bak |
| `password authentication failed` | `.env` değişti, secrets eski | `scripts\dev-secrets.ps1` |
| `BrokerUnreachableException` | RabbitMQ kapalı ya da 5672 açık değil | `docker compose up -d rabbitmq` |
| Breakpoint içi boş daire, durmuyor | Eski derleme ya da yanlış klasör | VS Code'da `YgzBank` klasörünü açtığından emin ol, F5'i tekrar dene |
| Compliance notların bir kısmını hiç görmüyor | Docker'daki Compliance da çalışıyor | `docker compose stop compliance` |
