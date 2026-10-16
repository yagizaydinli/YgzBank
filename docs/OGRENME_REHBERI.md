# YgzBank Öğrenme Rehberi

Her adım aynı düzende: **ne yaptık → kavramlar → dene → kendi cümlelerinle anlat**.
Güncel mimari diyagramı için: [README](../README.md)

---

## Aşama 0 · Adım 0.1: İskelet ve ilk Docker ortamı

### Ne yaptık

| Dosya | Görevi |
|---|---|
| `docker-compose.yml` | Hangi container'ların hangi ayarla çalışacağını tanımlar. Şimdilik yalnız PostgreSQL. |
| `.env.example` | Hangi gizli değerlerin gerektiğini gösteren şablon. Git'e girer, gerçek parola içermez. |
| `.env` | Gerçek değerler. Git'e **girmez**. |
| `.gitignore` | Git'in takip etmeyeceği dosyalar (.env, derleme çıktıları...). |
| `README.md` | En üstte güncel mimari diyagramı, altında rota ve komutlar. |

Neden Kafka, RabbitMQ ve Redis'i şimdi eklemedik? Çünkü henüz onlara ihtiyaç duyan bir kodumuz yok. Bir aracı ihtiyacı hissetmeden kurmak, onu neden kullandığını öğrenmeden kullanmak demek. Geçen sefer işleri karıştıran şey de buydu.

### Kavramlar

**Image ve container.** Image bir tarif ya da kalıptır: içinde PostgreSQL programı ve çalışması için gereken dosyalar var, değişmez. Container o kalıptan üretilmiş, çalışan bir kopyadır. Bir image'dan istediğin kadar container çalıştırabilirsin. Sınıf ve nesne ilişkisine benzer: `postgres:17-alpine` sınıf, `ygzbank-postgres-1` nesne.

**Image etiketi (tag).** `postgres:17-alpine` içindeki `17` ana sürümdür. `latest` yazsaydık, bir gün image yenilendiğinde habersizce PostgreSQL 18'e geçebilirdik ve veri dosyası biçimi uyuşmadığı için veritabanı açılmazdı. Sürümü sabitlemek, ortamın her gün aynı davranmasını sağlar.

**Volume.** Container'ın içindeki dosyalar container silinince yok olur. Veritabanı gibi kalıcı olması gereken veriyi container'ın dışında, Docker'ın yönettiği bir alanda (volume) tutarız. Container'ı silip yeniden yaratsan da `postgres-data` volume'ü durduğu sürece veri yerinde kalır.

**Port eşlemesi ve 127.0.0.1.** Container kendi küçük ağında yaşar; dışarıdan erişmek için bilgisayarındaki bir portu container'ın portuna bağlarız. `127.0.0.1:5432:5432` "yalnız bu bilgisayardan erişilsin" demektir. Sadece `5432:5432` yazsaydık, aynı ağdaki başka cihazlar da bağlanmayı deneyebilirdi. Bu, projedeki ilk güvenli yazılım kuralımız: **gereğinden fazlasını açma.**

**Healthcheck.** Container'ın "çalışıyor" görünmesi, içindeki programın hazır olduğu anlamına gelmez. PostgreSQL ilk açılışta birkaç saniye kurulum yapar ve o sırada bağlantı kabul etmez. Healthcheck, Docker'a "hazır olup olmadığını şu komutla anla" der. İleride servislerimiz postgres `healthy` olmadan başlamayacak; aksi hâlde servis açılırken veritabanına bağlanamayıp çöker.

**Secret'ları ayırma.** Parolayı compose dosyasına yazsaydık, git geçmişine girerdi. Sonradan silsen bile geçmişte kalır ve depoyu gören herkes görür. Bu yüzden değer `.env`'de durur, compose dosyası yalnız `${POSTGRES_PASSWORD}` diye ona referans verir. `:?` eki, `.env`'de parola yoksa ortamın hiç başlamamasını sağlar. Hata vermek, boş parolayla açılmaktan iyidir (**fail closed**).

### Dene

```powershell
# Ortamı başlat (-d: arka planda çalıştır)
docker compose up -d

# Container'ların durumunu gör; STATUS sütununda "healthy" yazmalı
docker compose ps

# Container'ın içine girip veritabanlarını listele
docker compose exec postgres psql -U ygzbank_admin -d ygzbank -c "\l"

# Volume'ün kalıcılığını gör: bir tablo oluştur, container'ı sil, geri getir
docker compose exec postgres psql -U ygzbank_admin -d ygzbank -c "CREATE TABLE deneme (id int); INSERT INTO deneme VALUES (42);"
docker compose down
docker compose up -d
docker compose exec postgres psql -U ygzbank_admin -d ygzbank -c "SELECT * FROM deneme;"

# Temizlik: deneme tablosunu sil
docker compose exec postgres psql -U ygzbank_admin -d ygzbank -c "DROP TABLE deneme;"
```

`docker compose down` container'ı siler ama volume'e dokunmaz; bu yüzden `42` geri gelir. `docker compose down -v` yazsaydın volume de silinirdi ve tablo kaybolurdu.

### Kendi cümlelerinle anlat

1. Image ile container arasındaki fark ne?
2. `docker compose down` sonrası veri neden kaybolmadı? Hangi komut kaybettirirdi?
3. Container "running" iken neden hâlâ "healthy" olmayabilir?
4. Parolayı neden doğrudan `docker-compose.yml`'e yazmadık?
5. Port eşlemesinin başına `127.0.0.1` yazmasaydık ne değişirdi?

### Yanıtlarının özeti (15.10.2026)

Beşi de doğruydu. Eklenen notlar:
- Aynı image'dan birçok container çalışabilir; container değişikliklerini kendi yazılabilir katmanına yazar, image değişmez.
- Git'e giren parolanın tek çözümü silmek değil, **parolayı değiştirmek (rotate)**.
- Docker açtığı portlar için güvenlik duvarı kurallarını kendisi ayarlayabilir; bu yüzden portu kaynağında (`127.0.0.1`) kısıtlıyoruz.

---

## Aşama 0 · Adım 0.2: Onboarding servisi ve Dockerfile

### Ne yaptık

Hesap açılış başvurularını alan ilk microservice'i yazdık ve container'da çalıştırdık.

| Dosya | Görevi |
|---|---|
| `src/Onboarding/Onboarding.Api/Program.cs` | Giriş noktası: servis kayıtları (DI), ara katmanlar (middleware), endpoint'ler |
| `Applications/ApplicationEndpoints.cs` | `POST /api/v1/applications`, `GET /api/v1/applications/{id}` |
| `Applications/ApplicationValidator.cs` | Gelen isteğin doğrulanması (allowlist, uzunluk sınırları) |
| `Applications/NationalIdValidator.cs` | TCKN kontrol hanesi algoritması ve maskeleme |
| `Applications/ApplicationContracts.cs` | İstek ve cevap biçimleri (HTTP sözleşmesi) |
| `Applications/OnboardingApplication.cs` | Başvurunun servis içindeki modeli |
| `Applications/ApplicationStore.cs` | Depo arayüzü ve bellekte çalışan uygulaması |
| `Dockerfile` | İki aşamalı image tarifi |
| `.dockerignore` | Image'a girmeyecek dosyalar (`.env` dahil) |
| `Onboarding.http` | Editörden tek tıkla deneme istekleri |
| `global.json` | Hangi .NET SDK sürümüyle derleneceğini sabitler |

Bir dosyayı okurken sıra önerisi: `Program.cs` → `ApplicationEndpoints.cs` → `ApplicationValidator.cs` → `NationalIdValidator.cs` → geri kalanlar.

### Kavramlar

**Bir isteğin yolculuğu.** `POST /api/v1/applications` geldiğinde:
1. Kestrel (ASP.NET Core'un web sunucusu) isteği alır.
2. Middleware'lerden sırayla geçer: önce `UseExceptionHandler` (hata olursa yakalayacak ağ), sonra `UseStatusCodePages`.
3. Routing, adresi ve metodu `CreateApplication` metoduna eşler.
4. ASP.NET Core JSON gövdeyi `CreateApplicationRequest`'e çevirir; `IApplicationStore`'u DI'dan getirir.
5. Metodumuz doğrular → kaydeder → loglar → `201 Created` döner.

**Dependency Injection (DI).** `CreateApplication` metodu depoyu kendisi oluşturmuyor (`new InMemoryApplicationStore()` yazmıyor); parametre olarak istiyor, ASP.NET Core veriyor. Neden? 0.3'te depoyu PostgreSQL'e geçireceğiz ve endpoint koduna dokunmadan yalnız `Program.cs`'teki kayıt satırını değiştireceğiz. Arayüz (`IApplicationStore`) bu değiştirilebilirliğin sözleşmesi.

**Singleton.** Depo `AddSingleton` ile kaydedildi: uygulama boyunca tek örnek. `AddScoped` deseydik her istek yeni, boş bir depo görürdü ve az önce kaydedilen başvuru bir sonraki istekte bulunamazdı.

**Girdi doğrulama: allowlist.** Kötü karakterleri tek tek yasaklamaya çalışmak (denylist) her zaman bir şeyi unutur. Bunun yerine kabul edileni tarif ediyoruz: ad yalnız harf/boşluk/kesme/tire ve 2-50 karakter, telefon `5` ile başlayan 10 rakam, kanal yalnız `MOBILE` ya da `BRANCH`. Gerisi reddedilir. Uzunluk sınırları da çok büyük girdilerle sunucuyu yorma girişimlerini keser.

**TCKN kontrol haneleri.** Son iki hane ilk dokuzdan hesaplanır, böylece yanlış yazılmış numaralar sisteme girmez. Bu numaranın gerçek bir kişiye ait olduğunu **kanıtlamaz**. O iş KYC adımında (Aşama 1) yapılacak. Biçim doğrulaması ile kimlik doğrulaması ayrı şeyler.

**Problem Details (RFC 9457).** Her hata aynı JSON biçiminde döner: `type`, `title`, `status`, doğrulama hatasında `errors`, bir de `traceId`. İstemci (React, React Native) hataları tek bir kodla işler. `traceId` ile bir kullanıcının gördüğü hatayı loglarda bulabiliriz.

**Kişisel veriyi koruma.** Üç ayrı önlem:
- **Log:** yalnız `ApplicationId` ve `Channel` yazılıyor. Loglara birçok kişi erişebilir; TCKN orada olmamalı (KVKK).
- **Cevap:** e-posta ve telefon hiç dönmüyor, TCKN maskeli (`100******46`). Gönderilmeyen veri sızamaz (veri minimizasyonu).
- **Ortam:** container `Production` ortamında çalışıyor; beklenmeyen hatada stack trace değil yalnız genel mesaj ve `traceId` döner.

**Multi-stage Dockerfile.** Derleme için gereken SDK büyük (~800 MB) ve çalışırken gereksiz. İlk aşamada derleyip, ikinci aşamaya yalnız derlenmiş çıktıyı kopyalıyoruz. Son image'da kaynak kod ve derleyici yok.

**Katman önbelleği.** Dockerfile önce yalnız `.csproj`'u kopyalayıp `restore` yapıyor, sonra kodun geri kalanını kopyalıyor. Docker her satırı katman olarak saklar ve girdisi değişmeyen katmanı yeniden çalıştırmaz. Sadece bir `.cs` dosyası değiştirdiğinde paket indirme adımı önbellekten gelir; derleme çok hızlanır.

**Root olmayan kullanıcı.** `USER $APP_UID` sayesinde uygulama `app` kullanıcısıyla çalışıyor (`uid=1654`). Uygulamada bir açık bulunsa bile saldırgan container içinde root olmaz.

**Bellek kalıcı değildir.** Container yeniden başlatıldığında başvurular kayboldu. 0.1'deki volume dersiyle aynı mesele: veriyi container ömründen bağımsız bir yerde tutmamız gerekiyor. 0.3'te PostgreSQL'e taşıyacağız.

### Dene

```powershell
# Image'ı derle ve container'ları başlat
docker compose up -d --build

# Sağlık kontrolü
Invoke-RestMethod http://127.0.0.1:5101/health

# Geçerli başvuru. Türkçe karakterlerin bozulmaması için gövdeyi UTF-8 bayt
# olarak gönderiyoruz (Windows PowerShell 5.1 varsayılan olarak başka bir
# kodlama kullanır ve "ş" gibi harfleri bozar).
$json = '{"firstName":"Ayşe","lastName":"Yılmaz","nationalId":"10000000146","email":"ayse@ornek.com","phone":"5321234567","channel":"MOBILE"}'
$cevap = Invoke-RestMethod -Method Post http://127.0.0.1:5101/api/v1/applications -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
$cevap

# Aynı başvuruyu kimliğiyle getir
Invoke-RestMethod "http://127.0.0.1:5101/api/v1/applications/$($cevap.id)"

# Logda TCKN var mı? (olmamalı)
docker compose logs onboarding

# Container içinde hangi kullanıcıyla çalışıyoruz? (app olmalı, root değil)
docker compose exec onboarding id

# Bellek kalıcı mı? Container'ı yeniden başlat ve aynı başvuruyu tekrar iste
docker compose restart onboarding
Invoke-RestMethod "http://127.0.0.1:5101/api/v1/applications/$($cevap.id)"
```

Son komut `404` hatası verir: başvuru kayboldu.

Editör kullanıyorsan aynı istekler [Onboarding.http](../src/Onboarding/Onboarding.Api/Onboarding.http) dosyasında hazır.

Kendin bozmayı da dene: `channel` alanına `mobile` yaz, TCKN'nin son hanesini değiştir, gövdeye `{bozuk` gönder. Her birinde nasıl bir cevap aldığına bak.

### Kendi cümlelerinle anlat

1. `CreateApplication` depoyu neden kendisi oluşturmuyor da parametre olarak istiyor?
2. Depoyu `AddSingleton` yerine `AddScoped` ile kaydetseydik ne olurdu?
3. TCKN kontrol hanesi doğruysa bu kişinin gerçekten var olduğunu gösterir mi? Neden?
4. Başvuru cevabında e-posta ve telefonu neden döndürmüyoruz?
5. Dockerfile'da `.csproj`'u kodun geri kalanından **önce** kopyalamanın faydası ne?
6. Container neden root yerine `app` kullanıcısıyla çalışıyor?

### Yanıtlarının özeti (15.10.2026)

1. **Interface tek başına yetmez.** Metot `new` ile depoyu kendisi oluştursaydı hem endpoint koduna bağlanırdı hem de her istek yeni, boş bir depo görürdü. Interface depodan **ne** beklendiğini söyler; DI onu **kimin** ve **kaç tane** oluşturacağına karar verir. Benzetme: şubede tek dosya dolabı, memurlar dolabı kendileri almaz, şube verir.
2. **Scoped ile her istek yeni depo alırdı.** POST başvuruyu bir dolaba koyar, istek bitince dolap çöpe gider. GET yeni ve boş dolaba bakar, sonuç 404. Ama 0.3'te PostgreSQL deposu Scoped olacak: veri nesnenin içinde değil veritabanında durduğu için nesnenin ölmesi veriyi etkilemez.
3. **Doğru: TCKN birine ait olmayabilir.** Algoritma herkese açık, kurala uyan numara üretilebilir. Üç ayrı soru var: biçim doğru mu (algoritma), böyle biri var mı (nüfus sorgusu), başvuran o mu (çip, yüz, OTP). Son ikisi KYC'nin işi.
4. **Kişisel veri olması yetmez, ölçüt ihtiyaç.** Ad soyad da kişisel veri ama ekranda gerekli. E-posta ve telefon bu ekranda gerekmiyor (veri minimizasyonu, KVKK). Açık risk: GET'te henüz kimlik doğrulama yok (IDOR); Aşama 3'te kapanacak.
5. **NuGet'in yanında asıl fayda katman önbelleği.** Kod değişince yalnız alttaki katmanlar yeniden çalışır; paketler yeniden inmez. Kural: az değişen üstte, sık değişen altta.
6. **En az yetki ilkesi.** Canlı denemede `app` kullanıcısı uygulama dosyasını ezemedi, `/etc/shadow`'u okuyamadı, sistem klasörüne program koyamadı; root üçünü de yapabildi. Uygulamada açık çıkarsa saldırgan uygulamanın yetkisiyle çalışır. Container çekirdeği ana makineyle paylaştığı için root, container'dan kaçışı da kolaylaştırır.

---

## Aşama 0 · Adım 0.3: PostgreSQL'e kalıcılık

### Ne yaptık

Başvurular artık container yeniden başlasa da, `docker compose down` yapılsa da kaybolmuyor.

| Dosya | Görevi |
|---|---|
| `infra/postgres/init/onboarding.sql` | Servise özel veritabanı (`onboarding`) ve kullanıcı (`onboarding_app`); idempotent |
| `Persistence/OnboardingDbContext.cs` | C# tipi ↔ tablo eşlemesi (EF Core) |
| `Persistence/OnboardingDbContextFactory.cs` | `dotnet ef` araçlarının uygulama çalışmadan DbContext oluşturması |
| `Persistence/Migrations/` | Şema tarifi: `applications` tablosunu oluşturan ilk migration |
| `Applications/ApplicationStore.cs` | Bellek deposu kaldırıldı, yerine EF Core deposu (asenkron) |
| `Program.cs` | DbContext kaydı, Scoped depo, `/health/live` ve `/health/ready` |
| `Dockerfile` | `migrator` aşaması: migration bundle |
| `docker-compose.yml` | `postgres-init` ve `onboarding-migrator` işleri, `depends_on` zinciri |
| `dotnet-tools.json` | `dotnet-ef` aracının sabit sürümü (10.0.12) |

Başlatma sırası:

```
postgres (healthy) → postgres-init (biter) → onboarding-migrator (biter) → onboarding
```

### Kavramlar

**Database per service.** Her microservice'in kendi veritabanı ve kendi kullanıcısı var. Denemede, başka bir servisin kullanıcısı `onboarding` veritabanına bağlanmaya çalışınca `User does not have CONNECT privilege` hatası aldı. Neden önemli? Customer servisi Onboarding'in tablosunu doğrudan okusaydı, Onboarding bir sütunun adını değiştirdiği gün Customer habersizce bozulurdu. Servisler birbirinin verisine yalnız API ya da mesaj üzerinden ulaşır. Bu bağımsızlığın bedeli: iki servisin verisini tek bir SQL JOIN ile birleştiremezsin. Bu sorunla 0.4'te karşılaşacağız.

**En az yetki, veritabanında.** `onboarding_app` yalnız kendi veritabanının sahibi. Yeni kullanıcı ya da veritabanı oluşturamıyor (`Only roles with the CREATEROLE attribute may create roles`). Servisin parolası sızsa bile saldırgan diğer servislerin verisine ya da yönetici yetkisine ulaşamaz. Yönetici parolası yalnız `postgres-init` işinde kullanılıyor, uygulamada hiç yok.

**Tek seferlik işler (init job).** `postgres-init` ve `onboarding-migrator` sürekli çalışmıyor: işini yapıyor ve `Exited (0)` ile kapanıyor. Compose'ta `depends_on` üç koşul alır:
- `service_started`: container başladı (içi hazır olmayabilir).
- `service_healthy`: healthcheck geçti (0.1'deki healthcheck burada işe yarıyor).
- `service_completed_successfully`: iş hatasız bitti.

**İdempotent betik.** Init işi her `up`'ta çalışıyor. Betik "yoksa oluştur" mantığıyla yazıldığı için ikinci çalıştırmada `CREATE` satırları atlanıyor, hata çıkmıyor. Gerçek hayatta yeniden denenebilecek her iş (deployment, migration, mesaj işleme) böyle yazılır. Bu kavram Aşama 1'de mesajlar için tekrar karşımıza çıkacak.

**ORM ve EF Core.** EF Core, C# nesnelerini SQL'e çevirir: `dbContext.Applications.Add(...)` + `SaveChangesAsync` bir `INSERT`, `FirstOrDefaultAsync(a => a.Id == id)` bir `SELECT ... WHERE id = @p` olur. Değerler SQL metnine gömülmez, **parametre** olarak gider. Bu yüzden SQL injection mümkün değil. Ayrıca EF bu parametrelerin değerlerini varsayılan olarak loglamıyor: veritabanı kapalıyken alınan hata loglarında bile TCKN yok.

**Migration.** Şemanın sürüm geçmişi. Model değişince `dotnet ef migrations add` yeni bir dosya üretir; EF hangi migration'ların uygulandığını `__EFMigrationsHistory` tablosunda tutar ve yalnız eksikleri uygular. İkinci `up`'ta migrator `No migrations were applied. The database is already up to date.` dedi. Paylaşılmış bir migration dosyası değiştirilmez, yenisi eklenir.

**Migration neden uygulama açılışında değil?** Üretimde aynı servisten birden çok kopya aynı anda açılır; hepsi şemayı aynı anda değiştirmeye çalışırsa çakışır. Ayrıca şema değişikliği geri alınması zor bir iştir, ayrı ve denetlenebilir bir adım olmalı. Migration bundle bu yüzden ayrı bir container'da çalışıyor; gerçek projelerde CI/CD hattında ya da Kubernetes Job olarak çalışır.

**Asenkron G/Ç.** Bellekteki sözlüğe erişim nanosaniye sürer; veritabanına gidiş ağ üzerinden milisaniyeler. `await` beklerken thread'i bırakır ve sunucu o sırada başka istekleri işler. `CancellationToken` sayesinde istemci bağlantıyı keserse sorgu da yarıda kesilir.

**Liveness ve readiness.** Denemede PostgreSQL durdurulunca `/health/live` → `200`, `/health/ready` → `503` döndü. İki soru, iki ayrı tepki:
- Liveness başarısızsa süreç kilitlenmiştir: **yeniden başlat**.
- Readiness başarısızsa süreç sağlıklıdır ama bağımlılığı yoktur: **bu kopyaya istek göndermeyi kes**, yeniden başlatma. Yeniden başlatmak veritabanını geri getirmez, yalnız yük ekler.

**Fail fast.** Bağlantı cümlesi yoksa uygulama açılışta anlaşılır bir mesajla çöküyor. Bağlantısız açılıp ilk istekte gizemli bir hata vermesinden iyidir.

**Paket seçimi.** Sürümler tam sabit (`10.0.12`). Yalnız açık kaynak lisanslı ve yayınlanmasının üzerinden en az iki hafta geçmiş sürümler: EF Core 10.0.13 üç günlük olduğu için 10.0.12 seçildi. Yeni sürümlerde hata ve ele geçirilmiş paket (tedarik zinciri saldırısı) riski daha yüksek.

### Açık konular (bilerek sonraya bırakıldı)

- **Veritabanı kapalıyken POST `500` dönüyor.** Ayrıntı sızmıyor, ama doğru kod `503` olurdu ve istemci "sonra tekrar dene" diyebilirdi. Geçici hatalarda yeniden deneme (retry) ve doğru hata kodu dayanıklılık konusunda ele alınacak.
- **TCKN veritabanında açık metin.** Yönetici `SELECT` ile görebiliyor. Alan bazlı şifreleme ve erişim denetimi güvenlik aşamasında (Aşama 3).
- **Veritabanı bağlantısı şifresiz (TLS yok).** Şimdilik yalnız compose'un iç ağında gidiyor; Aşama 3'te ele alınacak.

### Dene

```powershell
# Tüm zinciri başlat
docker compose up -d --build

# Tek seferlik işler dahil durumu gör (Exited (0) = başarıyla bitti)
docker compose ps -a

# Migrator ne yaptı?
docker compose logs onboarding-migrator

# Bir başvuru oluştur (0.2'deki $json ve komut), sonra servisi yeniden başlat
$json = '{"firstName":"Ayşe","lastName":"Yılmaz","nationalId":"10000000146","email":"ayse@ornek.com","phone":"5321234567","channel":"MOBILE"}'
$cevap = Invoke-RestMethod -Method Post http://127.0.0.1:5101/api/v1/applications -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
docker compose restart onboarding
Invoke-RestMethod "http://127.0.0.1:5101/api/v1/applications/$($cevap.id)"

# Tabloya yönetici olarak bak
docker compose exec postgres psql -U ygzbank_admin -d onboarding -c "SELECT id, channel, status, created_at FROM applications;"

# EF'in tuttuğu migration geçmişi
docker compose exec postgres psql -U ygzbank_admin -d onboarding -c "SELECT * FROM \"__EFMigrationsHistory\";"

# Liveness ve readiness farkı: veritabanını durdur, ikisine bak, geri başlat
docker compose stop postgres
Invoke-WebRequest http://127.0.0.1:5101/health/live -UseBasicParsing | Select-Object StatusCode
try { Invoke-WebRequest http://127.0.0.1:5101/health/ready -UseBasicParsing } catch { $_.Exception.Response.StatusCode.value__ }
docker compose start postgres
```

### Kendi cümlelerinle anlat

1. Customer servisi de bu PostgreSQL sunucusunu kullanacak. Neden Onboarding'in tablosunu doğrudan okumasına izin vermiyoruz?
2. `postgres-init` neden her `up`'ta çalışabiliyor da hata vermiyor? Bu özelliğin adı ne?
3. Migration'ı uygulama açılışında (`Program.cs` içinde) uygulasaydık, servisten 3 kopya çalışan bir ortamda ne olabilirdi?
4. Veritabanı kapandığında `/health/live` ve `/health/ready` ne döner? Her birine verilecek doğru tepki ne?
5. 0.2'de depo Singleton'dı, şimdi Scoped. Bu değişiklik neden artık doğru?
6. Uygulama neden yönetici kullanıcısıyla (`ygzbank_admin`) değil, `onboarding_app` ile bağlanıyor?

### Yanıtlar (16.10.2026)

Bu adımda yanıtları ben yazdım; özeti:
1. Tabloyu paylaşmak servisleri şema üzerinden gizlice bağlar; veri API ya da mesajla paylaşılır.
2. Betik idempotent: `WHERE NOT EXISTS` ile var olan atlanır.
3. Üç kopya aynı anda şemayı değiştirmeye çalışır; çakışma, yarım şemayla açılan kopyalar ve her kopyada fazladan DDL yetkisi.
4. Live `200` (yeniden başlatma gerekmez), ready `503` (trafiği kes).
5. Veri artık nesnede değil veritabanında; ayrıca DbContext thread güvenli değil ve değişiklikleri hafızasında tutar.
6. En az yetki: sızıntıda kaybedilen en fazla Onboarding verisi olur.

Kendini sınama sorusuna yanıtın doğruydu: Customer, Onboarding'e istek atarak öğrenecek. 0.4 tam olarak bu.

---

## Aşama 0 · Adım 0.4: Customer servisi ve servisler arası HTTP

### Ne yaptık

İkinci microservice'i yazdık ve iki servisi ilk kez birbiriyle konuşturduk.

| Dosya | Görevi |
|---|---|
| `infra/postgres/init/service-database.sql` | `onboarding.sql` genelleştirildi: aynı betik her servis için değişkenle çalışıyor |
| `src/Customer/Customer.Api/` | Yeni servis: müşteri kaydı, müşteri kartı, Müşteri 360 |
| `Customer.Api/Onboarding/OnboardingClient.cs` | Onboarding'e HTTP isteği atan typed client |
| `Customer.Api/Customers/NationalIdValidator.cs` | Onboarding'deki dosyanın **bilinçli kopyası** |
| `Onboarding.Api/.../ApplicationEndpoints.cs` | Yeni uç: `POST /api/v1/applications/search` |
| `Onboarding.Api/.../AddNationalIdIndex` | İkinci migration: TCKN'ye indeks |
| `docker-compose.yml` | `customer-migrator`, `customer`; init işi iki servisi hazırlıyor |

Müşteri 360 isteğinin yolu:

```
Sen → Customer (:5102) → customer DB'den müşteri
                       → HTTP POST onboarding:8080/api/v1/applications/search
                            → Onboarding → onboarding DB'den başvurular
                       ← ikisini birleştirip döner
```

### Denemede ne gördük

| Durum | Müşteri 360 | Müşteri kartı | Customer readiness |
|---|---|---|---|
| Her şey çalışıyor | `200`, 20-170 ms (ilk istek 2,8 sn) | `200` | `Healthy` |
| Onboarding **kapalı** (`stop`) | `500`, **4 sn** sonra | `200`, 8 ms | `Healthy` |
| Onboarding **donmuş** (`pause`) | `500`, **100 sn** sonra | | |

### Kavramlar

**Senkron çağrı = çalışma zamanı bağımlılığı.** 0.3'te tablo bağımlılığını kaldırdık, ama HTTP çağrısıyla yeni bir bağ geldi: Müşteri 360'ın başarısı ve hızı artık Onboarding'in başarısı ve hızına bağlı. Onboarding'in her sorunu Customer'a taşınıyor. Buna **zincirleme arıza (cascading failure)** denir.

**Kapalı servis, donmuş servisten iyidir.** Kapalı Onboarding'de Customer 4 saniyede "bulunamadı" hatası aldı (`Name or service not known`: container ağdan çıkınca DNS adı da kayboluyor). Donmuş Onboarding ise bağlantıyı kabul etti ama hiç cevap vermedi; Customer HttpClient'ın varsayılan **100 saniyelik** zaman aşımına kadar bekledi. Gerçek hayatta donma çok daha sık görülür: aşırı yük, kilitlenmiş bir veritabanı, uzun bir GC duraklaması. Ve daha tehlikelidir: bekleyen her istek Customer'da bir bağlantı ve bellek tutar. Yoğun trafikte Customer'ın kendisi de tükenir ve tamamen sağlıklı olan "müşteri kartı" ucu bile cevap veremez hâle gelir.

**Bağımsızlığı korumak.** Üç bilinçli karar Customer'ı Onboarding'den kısmen bağımsız tuttu:
- `depends_on`'da Onboarding yok: Customer, Onboarding kapalıyken de açılabiliyor.
- Readiness yalnız Customer'ın kendi veritabanına bakıyor. Onboarding'e de baksaydı, Onboarding kapanınca Customer da "hazır değil" sayılır ve load balancer Customer'a hiç trafik göndermezdi; müşteri kartı da çalışmazdı.
- Müşteri kartı (`GET /customers/{id}`) Onboarding'i çağırmıyor: Onboarding kapalıyken `200` döndü.

**Database per service'in bedeli.** Müşteri ve başvurular farklı veritabanlarında; tek bir SQL `JOIN` ile birleştirilemiyor. Birleştirme uygulama kodunda, ağ üzerinden yapılıyor (API composition). Bu daha yavaş ve daha kırılgan; karşılığında servisler bağımsız.

**Tolerant reader.** Customer, Onboarding'in cevabındaki her alanı değil yalnız ihtiyaç duyduklarını (`id`, `channel`, `status`, `createdAt`) tanımlıyor; gerisini yok sayıyor. Onboarding cevabına yeni bir alan eklediğinde Customer bozulmuyor. İki servis C# sınıfı paylaşmıyor: aradaki sözleşme JSON'un biçimi.

**Kod kopyalamak bazen doğrudur.** `NationalIdValidator` iki serviste ayrı ayrı var. Ortak bir kütüphane iki servisi derleme zamanında bağlar: kütüphane değişince ikisi birden yeniden yayınlanmak zorunda kalır. Kural: küçük, kararlı yardımcılar kopyalanabilir; iş mantığı kopyalanmaz (sahibi tek bir servis olmalı). Gerçekten ortak kod gerekirse sürümlü bir NuGet paketi olur.

**Benzersizliği veritabanı uygular.** "Önce var mı diye bak, yoksa ekle" yaklaşımında iki istek aynı anda "yok" görüp ikisi de ekler (**race condition**). Denemede aynı anda 5 kayıt isteği gönderdik: tam olarak **bir** `201`, dört `409`. Kuralı benzersiz indeks (`ux_customers_national_id`) uyguluyor; kod yalnız PostgreSQL'in `23505` hata kodunu yakalayıp `409 Conflict`'e çeviriyor.

**İndeks.** Onboarding'de TCKN'ye göre arama için `ix_applications_national_id` eklendi (ikinci migration). Kitabın sonundaki dizin gibi: tabloyu baştan sona okumadan "bu TCKN hangi satırlarda?" sorusunu cevaplar. Bedeli her `INSERT`'te indeksin de güncellenmesi. Onboarding'deki indeks benzersiz değil (bir kişinin çok başvurusu olabilir), Customer'daki benzersiz.

**Kişisel veri adrese yazılmaz.** Arama `GET /applications?nationalId=...` değil, gövdesinde TCKN olan `POST /applications/search`. Adresler web sunucusu, proxy, tarayıcı geçmişi ve izleme araçlarının hepsinde loglanır; gövde varsayılan olarak loglanmaz.

**Compose ağında adresler.** Customer, Onboarding'e `http://onboarding:8080` ile ulaşıyor: servis adı DNS adıdır ve port container'ın **iç** portudur (bilgisayara açtığımız 5101 değil). Container içinde `127.0.0.1` container'ın kendisidir.

**IHttpClientFactory.** HttpClient her istekte `new` ile oluşturulup atılırsa işletim sisteminin bağlantı kaynakları tükenir (socket exhaustion); tek bir HttpClient sonsuza dek tutulursa DNS değişikliklerini kaçırır. `AddHttpClient<OnboardingClient>` alttaki bağlantı havuzunu yönetir.

**Hata yolunu da test et.** Genelleştirdiğimiz init betiği, parola eksikken mesajı doğru yazıyor ama psql'in `\quit` komutu çıkış kodu almadığı için `0` (başarılı) ile çıkıyordu; compose servisleri başlatırdı. Yalnız mutlu yolu deneseydik fark etmezdik. Düzeltme: bilinçli bir SQL hatası, `ON_ERROR_STOP` ile çıkış kodu `3`.

### Açık konular

- **Zaman aşımı, retry ve devre kesici yok.** 0.5'in konusu.
- **Onboarding'in arama ucunda kimlik doğrulama yok.** TCKN bilen herkes sorgulayabilir; servisler arası kimlik doğrulama Aşama 3'te.
- **Müşteri 360, Onboarding kapalıyken tamamen hata veriyor.** Oysa müşteri bilgisi elimizde; "başvurular şu an gösterilemiyor" diyerek kısmi cevap dönebilirdik (graceful degradation). 0.5'te.

### Dene

```powershell
# Tümünü derle ve başlat
docker compose up -d --build
docker compose ps -a

# Müşteri oluştur (Türkçe karakter için UTF-8 bayt)
$json = '{"firstName":"Ayşe","lastName":"Yılmaz","nationalId":"10000000146"}'
$musteri = Invoke-RestMethod -Method Post http://127.0.0.1:5102/api/v1/customers -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))

# Aynı isteği tekrar gönder: 409 beklenir
try { Invoke-RestMethod -Method Post http://127.0.0.1:5102/api/v1/customers -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json)) } catch { $_.Exception.Response.StatusCode.value__ }

# Müşteri 360 (Customer + Onboarding)
Invoke-RestMethod "http://127.0.0.1:5102/api/v1/customers/$($musteri.id)/overview" | ConvertTo-Json -Depth 5

# 1) Onboarding'i KAPAT ve tekrar dene. Süreyi ölç.
docker compose stop onboarding
Measure-Command { try { Invoke-RestMethod "http://127.0.0.1:5102/api/v1/customers/$($musteri.id)/overview" } catch { $_.Exception.Response.StatusCode.value__ } }
# Müşteri kartı hâlâ çalışıyor mu?
Invoke-RestMethod "http://127.0.0.1:5102/api/v1/customers/$($musteri.id)"
docker compose start onboarding

# 2) Onboarding'i DONDUR ve tekrar dene. Yaklaşık 100 saniye bekleyeceksin.
docker compose pause onboarding
Measure-Command { try { Invoke-RestMethod "http://127.0.0.1:5102/api/v1/customers/$($musteri.id)/overview" -TimeoutSec 130 } catch { $_.Exception.Message } }
docker compose unpause onboarding

# Customer'ın logunda hatanın nedenini gör
docker compose logs customer --tail 40
```

### Kendi cümlelerinle anlat

1. Onboarding **kapalıyken** Müşteri 360 4 saniyede, **donmuşken** 100 saniyede hata verdi. Hangisi Customer için daha tehlikeli? Neden?
2. Customer'ın readiness kontrolüne "Onboarding'e ulaşabiliyor muyum?" kontrolünü de ekleseydik, Onboarding kapanınca ne olurdu?
3. Müşteri kaydında neden önce "bu TCKN var mı?" diye bakıp sonra eklemiyoruz?
4. `NationalIdValidator` neden iki serviste ayrı ayrı var, ortak bir projede değil?
5. Onboarding'deki arama ucu neden `GET ?nationalId=...` değil de `POST` gövdesiyle çalışıyor?
6. Customer, Onboarding'in cevabındaki `fullName` alanını tanımlamıyor. Onboarding yarın cevaba yeni bir alan eklerse Customer'a ne olur?

### Yanıtlar (16.10.2026)

Bu adımda da yanıtları ben yazdım; özeti:
1. Donmuş servis daha tehlikeli: bekleyen istekler Customer'ın kaynaklarını tüketir ve sağlıklı uçları da çökertir.
2. Customer da "hazır değil" sayılır ve Onboarding'siz yapabileceği işler de durur: arıza yayılır.
3. "Bak, yoksa ekle" aynı anda iki kez geçer (race condition); benzersiz indeks bunu atomik yapar.
4. Ortak proje servisleri derleme zamanında bağlar; küçük, kararlı yardımcı kopyalanabilir, iş mantığı kopyalanmaz.
5. Adresler her yerde loglanır; kişisel veri gövdede taşınır.
6. Hiçbir şey olmaz (tolerant reader). Ama alan **silmek** ya da **adını değiştirmek** bozucu değişikliktir; yeni API sürümü gerekir.

---

## Aşama 0 · Adım 0.5: Dayanıklılık (resilience)

### Ne yaptık

0.4'te gördüğümüz iki sorunu çözdük: donmuş Onboarding'i 100 saniye beklemek ve Onboarding yokken Müşteri 360'ın tamamen çökmesi.

| Dosya | Görevi |
|---|---|
| `Customer.Api/Onboarding/OnboardingResilience.cs` | Dört katmanlı dayanıklılık hattı |
| `Customer.Api/Program.cs` | `AddHttpClient<OnboardingClient>().AddOnboardingResilience()` |
| `Customer.Api/Customers/CustomerEndpoints.cs` | Onboarding'e ulaşılamazsa kısmi cevap |
| `Customer.Api/Customers/CustomerContracts.cs` | `applicationsAvailable` alanı; `null` ile `[]` farkı |
| `Customer.Api.csproj` | `Microsoft.Extensions.Http.Resilience` 10.10.0 (MIT, altında Polly, BSD-3) |

### Hat: dıştan içe dört katman

```
[1 Toplam zaman aşımı: 3 sn]
   [2 Yeniden deneme: en fazla 2 kez daha, ~200 ms → ~400 ms, jitter]
      [3 Devre kesici: 30 sn'de en az 4 deneme ve %50 hata → 15 sn açık]
         [4 Deneme başına zaman aşımı: 1 sn]
            → HTTP → Onboarding
```

### Denemede ne gördük

| Durum | 0.4 (korumasız) | 0.5 |
|---|---|---|
| Onboarding kapalı, ilk istek | `500`, 4 sn | `200` kısmi, 2,6 sn |
| Onboarding kapalı, sonraki istekler | `500`, 4 sn | `200` kısmi, **8 ms** (devre açık, Onboarding'e hiç gidilmiyor) |
| Onboarding donmuş, ilk istek | `500`, **100 sn** | `200` kısmi, 2,4 sn |
| Onboarding donmuş, sonraki istekler | `500`, 100 sn | `200` kısmi, 8 ms |
| Onboarding düzelince | | 15 sn sonra yarı açık deneme → tam veri |
| Müşteri kartı (hep) | `200` | `200` |

### Kavramlar

**Zaman aşımı (timeout).** Cevap vermeyen bir servisi ne kadar bekleyeceğine **sen** karar ver, varsayılana bırakma. İki ayrı zaman aşımı var: toplam (kullanıcının en fazla bekleyeceği süre, 3 sn) ve deneme başına (tek bir donmuş denemenin bütün süreyi yememesi için, 1 sn). Süre dolan deneme başarısız sayılır ve yeniden denenebilir.

**Yeniden deneme (retry).** Ağ kısa bir an kopabilir, servis o an yeniden başlıyor olabilir. Bu **geçici** hatalarda tekrar denemek çoğu zaman işe yarar. Üç kural:
- **Yalnız geçici hatalar:** bağlantı hatası, zaman aşımı, 5xx, 408, 429. `400` ya da `404` yeniden denenmez; istek yanlışsa tekrar göndermek sonucu değiştirmez.
- **Artan bekleme ve jitter:** hemen ve sabit aralıkla denemek zorlanan servisi daha da yorar. Bekleme katlanır (exponential backoff); üstüne eklenen küçük rastgelelik (jitter), yüzlerce istemcinin aynı anda tekrar denemesini (thundering herd) dağıtır.
- **Yalnız tekrarlanması güvenli isteklerde:** arama yalnız okuma yaptığı için iki kez çalışması zararsız. "Başvuru oluştur" yeniden denenseydi, ilk deneme aslında başarılı olmuş ama cevabı yolda kaybolmuşsa **iki başvuru** oluşurdu. Bunun çözümü idempotency anahtarı (Aşama 2).

**Devre kesici (circuit breaker).** Evdeki sigorta gibi çalışır:
- **Kapalı:** istekler geçer, hatalar sayılır.
- **Açık:** hata oranı eşiği aşınca istekler Onboarding'e **hiç gitmeden** anında reddedilir. Denemede istekler 2,5 saniyeden 8 ms'ye düştü.
- **Yarı açık:** bekleme süresi bitince tek bir deneme isteği geçer; başarılıysa devre kapanır, değilse yeniden açılır.

Faydası iki yönlü: Customer boşuna beklemez, zorlanan Onboarding de üstüne binen yükten kurtulup toparlanabilir. Retry tek başına zorlanan servise **daha çok** yük bindirir; devre kesici bunu dengeler.

**Kısmi cevap (graceful degradation).** Onboarding'e ulaşılamayınca Müşteri 360 artık çökmüyor: müşteri bilgisi tam, başvurular için `"applicationsAvailable": false` ve `"applications": null` dönüyor. `null` ile boş liste **bilerek farklı**:
- `[]` → "bu müşterinin başvurusu **yok**" (bildiğimiz bir gerçek)
- `null` → "başvuruları şu an **bilmiyoruz**"

Boş liste dönseydik şube personeli "başvurusu yok" sanıp mükerrer başvuru açtırabilirdi. Ekranda (Aşama 6) bu, "başvurular şu an gösterilemiyor" uyarısı olacak.

**Hangi hataları yutmalı?** Kısmi cevap yalnız "Onboarding'e şu an ulaşılamıyor" anlamındaki hatalarda veriliyor: devre açık, zaman aşımı, bağlantı hatası ya da 5xx. Onboarding `400` dönerse bu **bizim** kodumuzdaki bir hata demektir; onu "gösterilemiyor" diye gizlemek hatayı haftalarca fark edilmez kılar. O durumda `500` döner ve logda görünür.

**Bulgu: soğuk başlangıç ile kısa zaman aşımının çatışması.** Onboarding yeniden başladıktan sonraki ilk yarı açık deneme başarısız oldu. Yeni açılan servis ilk isteği yaklaşık 2 saniyede cevaplıyor (kod ilk kez derleniyor, EF modeli kuruluyor, veritabanı bağlantısı açılıyor); 1 saniyelik deneme zaman aşımı buna takıldı ve devre yeniden açıldı. Yarıda kesilen istek Onboarding'i yine de ısıttığı için bir sonraki yarı açık deneme 0,43 saniyede başarılı oldu. Toparlanma yalnız 15 saniye gecikti. Gerçek projelerde çözümler: servisi trafiğe açmadan önce ısıtmak (warm-up), ya da zaman aşımını ortalama süreye değil ölçülmüş en kötü durumlara (p99) göre seçmek. **Sayıları tahminle değil, ölçerek seç.**

### Hâlâ çözülmeyen

Bütün bu korumalar **sorunu hafifletiyor ama ortadan kaldırmıyor**: Onboarding kapalıyken Müşteri 360 hâlâ başvuruları gösteremiyor. Kalıcı çözüm, Customer'ın başvuru bilgisini **kendi tarafında** tutması: Onboarding "başvuru alındı" olayını yayınlar, Customer dinleyip kendi kopyasını günceller. O zaman Onboarding kapalıyken bile Müşteri 360 tam çalışır. Bu, Aşama 1'in (Kafka) konusu.

### Dene

```powershell
docker compose up -d --build customer

# Normal
$id = 'MUSTERI-ID'   # 0.4'te oluşturduğun müşterinin id'si
Invoke-RestMethod "http://127.0.0.1:5102/api/v1/customers/$id/overview" | ConvertTo-Json -Depth 5

# Onboarding'i durdur ve art arda 5 kez dene; sürelere bak
docker compose stop onboarding
1..5 | ForEach-Object { (Measure-Command { $script:r = Invoke-RestMethod "http://127.0.0.1:5102/api/v1/customers/$id/overview" }).TotalMilliseconds; "available: $($r.applicationsAvailable)" }

# Devre kesicinin loglarını gör
docker compose logs customer --since 2m | Select-String "Circuit|ulaşılamadı"

# Onboarding'i geri aç; 15 sn bekle ve tekrar dene
docker compose start onboarding
Start-Sleep 16
Invoke-RestMethod "http://127.0.0.1:5102/api/v1/customers/$id/overview" | ConvertTo-Json -Depth 5

# Aynısını dondurarak dene: docker compose pause onboarding / unpause onboarding
```

İlk denemede ya da Onboarding'in yeniden başlatılmasından sonra devrenin bir tur daha açık kaldığını görebilirsin: yukarıdaki "soğuk başlangıç" bulgusu.

### Kendi cümlelerinle anlat

Bu adımda en az birini sen yanıtla, ben düzelteyim:

1. Retry tek başına neden zorlanan bir servisi daha kötü hâle getirebilir? Devre kesici bunu nasıl dengeliyor?
2. Arama isteğini yeniden denemek güvenli; "başvuru oluştur" isteğini yeniden denemek neden tehlikeli?
3. Onboarding'e ulaşılamadığında `applications` için neden boş liste değil de `null` dönüyoruz?
4. Onboarding `400` döndüğünde neden kısmi cevap vermiyoruz da `500` dönüyoruz?
5. Toplam zaman aşımı (3 sn) ve deneme başına zaman aşımı (1 sn) neden ikisi birden var?
6. Bütün bu korumalara rağmen Onboarding kapalıyken Müşteri 360 hâlâ neyi gösteremiyor? Bunun kalıcı çözümü ne?

### Yanıtlar (16.10.2026)

1. Retry yükü katlar (retry fırtınası); devre kesici servise bir süre hiç gitmeyerek toparlanma payı verir.
2. Zaman aşımında isteğin işlenip işlenmediği bilinmez; tekrar göndermek çift başvuru açabilir. Çözüm: Idempotency-Key (Aşama 2).
3. `[]` "yok", `null` "bilmiyoruz" demek. "Bilmiyorum" ile "yok" asla aynı gösterilmez.
4. `400` bizim hatamız; gizlenirse fark edilmez. Geçici dış sorunlara esnek ol, kendi hatanı gizleme.
5. Deneme başına süre tek donmuş denemenin her şeyi yemesini engeller; toplam süre kullanıcıya verilen sözdür.
6. Başvuruları gösteremiyor. Kalıcı çözüm: Customer'ın olaylarla güncellenen kendi kopyası (eventual consistency).

---

# Aşama 1: Mesajlaşma

## Aşama 1 · Adım 1.1: RabbitMQ ile KYC komutu

### Ne yaptık

Başvuru alındığında Onboarding artık Compliance'a "bu kişinin kimliğini kontrol et" **komutunu** RabbitMQ kuyruğuna bırakıyor. Compliance, kuyruğu dinleyen bir arka plan işçisi.

```
Onboarding --(kyc.check)--> [exchange: ygzbank.compliance] --> [kuyruk: compliance.kyc-check] --> Compliance işçisi
```

| Dosya | Görevi |
|---|---|
| `docker-compose.yml` | `rabbitmq` (4.3.5, yönetim arayüzü yalnız localhost), `rabbitmq-init`, `compliance` |
| `infra/rabbitmq/init.sh` | vhost, exchange, kuyruk, bağlama, servis kullanıcıları ve yetkileri (idempotent, yönetim API'si) |
| `Onboarding.Api/Messaging/KycCheckRequested.cs` | Komutun biçimi (`kyc.check.v1`) |
| `Onboarding.Api/Messaging/RabbitMqPublisher.cs` | Tek bağlantı, publisher confirm, kalıcı mesaj |
| `Onboarding.Api/Applications/ApplicationEndpoints.cs` | Kayıttan sonra komutu bırakma (bilerek dual write) |
| `src/Compliance/Compliance.Worker/` | Yeni servis: kuyruğu dinleyen işçi, taklit nüfus sorgusu (1,5-3 sn) |

Seçilen sürümler: `rabbitmq:4.3.5-management-alpine` (MPL 2.0), `RabbitMQ.Client` 7.2.2 (Apache-2.0 / MPL-2.0), `curlimages/curl:8.22.0`. Hepsi en az iki haftalık. Bilerek MassTransit gibi üst seviye bir kütüphane kullanmadık: kavramları arada sihir olmadan görmek için.

### Denemede ne gördük

| Senaryo | Sonuç |
|---|---|
| Normal | Başvuru `201`, **15-146 ms**. KYC 1,5-3 sn sürüyor ama müşteri beklemiyor |
| TCKN 9 ile başlıyor | KYC `Rejected` (taklit kural) |
| Compliance **kapalı**, 3 başvuru | Üçü de `201`; kuyrukta 3 mesaj bekledi; Compliance açılınca üçü işlendi |
| İki işçi (`--scale compliance=2`), 10 iş | İşçiler işleri dönüşümlü aldı, her biri 6 iş bitirdi |
| İşçi KYC **sırasında öldürüldü** | Mesaj kuyrukta kaldı; işçi açılınca `TekrarTeslim=True` ile geldi ve tamamlandı |
| **RabbitMQ kapalı** | Müşteri `500` aldı, ama başvuru veritabanına **kaydedildi**; KYC komutu **hiç gitmedi** (dual write) |
| RabbitMQ geri geldi | Onboarding ve Compliance kendiliğinden yeniden bağlandı |

### Kavramlar

**Senkron çağrı yerine kuyruk.** 0.4'te Customer, Onboarding'i HTTP ile çağırıp **bekliyordu**; Onboarding'in her sorunu Customer'a taşındı. Burada Onboarding, Compliance'ı beklemiyor: komutu kuyruğa bırakıp hemen müşteriye cevap dönüyor. Compliance kapalıysa ya da yavaşsa iş kuyrukta birikir, kaybolmaz. İki servis artık **aynı anda ayakta olmak zorunda değil** (temporal decoupling). Bedeli: sonuç hemen belli değil. Başvuru "alındı" ama KYC'si henüz yapılmadı; sistem bir süre "arada" bir durumda.

**Komut ve olay.**
- **Komut:** "Şunu yap." Belli bir alıcıya gider, tek bir alıcı işler. Ad bir istek bildirir (`KycCheckRequested`). RabbitMQ kuyruğuna uyar.
- **Olay:** "Şu oldu." Kimin dinlediğini bilmeden yayınlanır, birçok servis bağımsız dinler. Ad geçmiş zamandır (`ApplicationSubmitted`). Kafka'ya uyar (1.4).

**RabbitMQ'nun parçaları.**
- **Exchange:** posta sıralama merkezi. Gönderen kuyruğu bilmez; mesajı exchange'e bir **routing key** (adres etiketi) ile bırakır. `direct` türü, etiketi birebir eşleşen kuyruğa iletir.
- **Kuyruk:** mesajın işlenene kadar beklediği yer. `quorum` türü (RabbitMQ 4'te önerilen) mesajları diske yazar ve sonsuza dek başarısız olan mesajları döndürmez.
- **Bağlama (binding):** "Bu exchange'e bu etiketle gelen mesaj bu kuyruğa." Gönderen ile alıcı arasındaki tek bağ bu; birbirlerini tanımıyorlar.
- **vhost:** RabbitMQ içinde ayrı bir alan. Yetkiler vhost bazında verilir.

**Mesajın kaybolmaması için üç ayar.**
- **Kalıcı mesaj** (`DeliveryMode = Persistent`) ve **kalıcı kuyruk:** RabbitMQ yeniden başlasa da mesaj diskte.
- **Publisher confirm:** Onboarding, RabbitMQ "aldım ve yazdım" demeden "gönderdim" saymıyor. `mandatory: true` ile hiçbir kuyruğa gitmeyen mesaj sessizce çöpe atılmıyor, hata dönüyor.
- **Manuel onay (ack):** Compliance onayı mesajı **aldığında** değil **işi bittiğinde** veriyor. Denemede işçi KYC'nin ortasında öldürüldü: onay gitmediği için mesaj kuyrukta kaldı ve işçi açılınca yeniden geldi.

**En az bir kez teslim (at-least-once).** Manuel onayın bir yan etkisi var: iş bitmiş ama onay gönderilemeden çökülürse, mesaj **ikinci kez** gelir. Yani alıcı aynı mesajı birden fazla alabilir ve işlemi bunu tolere edecek şekilde (**idempotent**) yazılmalı. KYC sorgusu yalnız okuma yaptığı için şimdilik zararsız; sonucu kaydetmeye başlayınca (1.3) bunu çözeceğiz.

**Prefetch ve rekabet eden tüketiciler (competing consumers).** İki işçi aynı kuyruğu dinleyince işler aralarında paylaşılır: yatay ölçekleme `--scale compliance=2` kadar kolay. `prefetch = 1` her işçinin aynı anda tek iş almasını sağlıyor. Daha yüksek olsaydı, bir işçi önündeki onlarca mesajla uğraşırken diğeri boşta bekleyebilirdi. Denemede işler 6/6 dağıldı.

**Zehirli mesaj (poison message).** Bozuk JSON ya da bilinmeyen tipte bir mesaj kaç kez denenirse denensin işlenemez. Kuyruğa geri koymak sonsuz döngü demek; bu yüzden `requeue: false` ile reddediliyor. **Şu an bu mesaj kayboluyor.** 1.3'te bir "dead-letter" kuyruğuna gidecek, sonradan incelenebilecek.

**Topolojiyi kim kurar?** Kuyruk ve exchange'i servisler değil `rabbitmq-init` işi kuruyor; yöntem `postgres-init` ile aynı. Böylece servis kullanıcılarına "oluşturma" yetkisi gerekmiyor:
- `onboarding_app`: yalnız `ygzbank.compliance` exchange'ine **yazabilir**.
- `compliance_app`: yalnız `compliance.kyc-check` kuyruğundan **okuyabilir**.
- İkisinin de yönetim arayüzüne giriş yetkisi yok.

**Mesajda kişisel veri.** KYC için TCKN ve ad soyad gerekli, mesajda var. Yani bu veriler RabbitMQ'nun diskinde ve yönetim arayüzünde görülebilir. Bu yüzden kuyruğu okuma yetkisi tek bir kullanıcıda; e-posta ve telefon ise mesaja hiç eklenmedi (veri minimizasyonu).

**Healthcheck, bağımlının ihtiyacına göre.** İlk denemede RabbitMQ healthcheck'i `ping` idi: düğüm ayaktaydı ama init işinin konuştuğu yönetim API'si (15672) henüz açılmamıştı, init işi düştü. `check_port_connectivity` ile düzeldi. 0.1'deki "çalışıyor ≠ hazır" dersinin bir başka yüzü.

**Sabit hostname.** RabbitMQ veriyi `rabbit@<hostname>` klasöründe tutuyor. Container yeniden yaratıldığında hostname değişseydi, volume'deki eski kuyrukları ve mesajları bulamazdı. Compose'ta `hostname: rabbitmq` bunu engelliyor.

**Dual write (bilerek bırakıldı).** Onboarding önce veritabanına, sonra RabbitMQ'ya yazıyor. Bu iki yazma **tek bir işlem değil**. RabbitMQ kapalıyken:
- Müşteri `500` aldı ve "başvurum alınmadı" sanıyor.
- Başvuru ise veritabanına kaydedildi ve sonsuza dek `Submitted` durumunda kalacak, çünkü KYC komutu hiç gitmedi.
- Müşteri tekrar denerse ikinci bir başvuru oluşur.

Sırayı tersine çevirmek de çözmez: önce mesaj gidip sonra kayıt başarısız olursa, Compliance veritabanında olmayan bir başvuruyu kontrol eder. Çözüm **transactional outbox** (1.2): mesaj, başvuruyla **aynı veritabanı işleminde** bir "giden kutusu" tablosuna yazılır; ayrı bir süreç onu sonradan RabbitMQ'ya taşır.

### Denemede kendi hatalarım (ölçüm dersleri)

İki test ilk seferde yanlış sonuç verdi; ikisi de kodda değil **ölçümdeydi**:
- İşçiyi "işlerken" öldürdüğümü sandım, ama araya giren komutlar yüzünden iş çoktan bitmişti. Çözüm: "KYC başladı" logunu görür görmez öldürmek.
- `docker logs --since` saat dilimi eki (`Z`) olmadan yerel saat sayıyor; Budapeşte'de 2 saat geriden saydığı için eski logları da topladı.
- RabbitMQ, ölen bir istemcinin bağlantısını hemen değil kısa bir gecikmeyle fark ediyor; öldürmenin hemen ardından kuyrukta tüketici hâlâ "1" görünüyordu.

Ders: Dağıtık sistemde bir şeyin "çalışmadığına" karar vermeden önce **ölçümün kendisini doğrula**.

### Dene

```powershell
docker compose up -d --build

# RabbitMQ yönetim arayüzü: http://127.0.0.1:15672 (kullanıcı/parola .env'deki RABBITMQ_ADMIN_*)
# Queues sekmesinde compliance.kyc-check'i aç.

# Bir başvuru gönder ve Compliance'ın logunu izle
$json = '{"firstName":"Ayşe","lastName":"Yılmaz","nationalId":"10000000146","email":"ayse@ornek.com","phone":"5321234567","channel":"MOBILE"}'
Invoke-RestMethod -Method Post http://127.0.0.1:5101/api/v1/applications -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
docker compose logs compliance --tail 5

# Compliance'ı durdur, birkaç başvuru gönder, kuyruğa bak (yönetim arayüzünde "Ready" artar)
docker compose stop compliance
# ... başvuruları gönder ...
docker compose exec rabbitmq rabbitmqctl list_queues -p ygzbank name messages_ready consumers
docker compose start compliance

# İki işçi
docker compose up -d --scale compliance=2 compliance
docker compose logs compliance --tail 20
docker compose up -d --scale compliance=1 compliance

# Dual write: RabbitMQ'yu durdur, başvuru gönder (500 alırsın), sonra veritabanına bak
docker compose stop rabbitmq
docker compose exec postgres psql -U ygzbank_admin -d onboarding -c "SELECT id, status, created_at FROM applications ORDER BY created_at DESC LIMIT 3;"
docker compose start rabbitmq
```

### Kendi cümlelerinle anlat

1. 0.4'teki HTTP çağrısıyla buradaki kuyruk arasındaki temel fark ne? Compliance kapalıyken ikisinde ne olur?
2. Compliance onayı (ack) mesajı aldığında değil işi bitince veriyor. Neden?
3. "En az bir kez teslim" ne demek? Alıcı tarafında neye dikkat etmek gerekir?
4. `prefetch = 1` yerine `100` seçseydik, iki işçili denemede ne değişirdi?
5. Neden servis kullanıcılarına kuyruk oluşturma yetkisi vermedik?
6. RabbitMQ kapalıyken müşteri `500` aldı ama başvuru kaydedildi. Bu neden tehlikeli? Sırayı tersine çevirmek neden çözmüyor?

---

## Sade resim (şube benzetmesi)

Bundan sonraki her adım bu benzetmeyle başlıyor; teknik ayrıntı arkasından geliyor.

| Şubede | Kodda |
|---|---|
| Başvuru masası | Onboarding servisi |
| Müşteri masası | Customer servisi |
| Kontrol odası | Compliance servisi (KYC) |
| Masanın kendi dosya dolabı | Servisin kendi veritabanı |
| Telefonla sormak (cevabı bekler) | HTTP çağrısı |
| Not kutusuna not bırakmak (beklemez) | RabbitMQ'ya mesaj |
| Resepsiyon (ileride) | BFF |

İstemciler: şimdilik masalara doğrudan **sen** gidiyorsun (PowerShell, `.http`). İleride müşteri **mobil uygulamadan** mobil resepsiyona, personel **şube ekranından** şube resepsiyonuna gelecek. KYC'nin istemcisi yok; tamamen içeride işleyen bir süreç.

---

## Aşama 1 · Adım 1.2: Transactional outbox

### Sade hâli

1.1'de başvuru masası iki ayrı iş yapıyordu: başvuruyu **dolaba** koyuyor, sonra kontrol odası için **not kutusuna** not bırakıyordu. Not kutusu bozukken başvuru dolaba giriyor ama not kayboluyordu.

Şimdi masa notu not kutusuna götürmüyor. Notu, başvuruyla **aynı anda, kendi dolabındaki "giden kutusu" çekmecesine** koyuyor. Ya ikisi birden dolaba girer ya hiçbiri. Ayrı bir **görevli** her saniye çekmeceye bakıyor ve gönderilmemiş notları not kutusuna taşıyor. Not kutusu bozuksa not çekmecede bekliyor.

```
Müşteri → Başvuru masası: [başvuru + not] → dolap (tek seferde)
                                              ↓ her saniye
                                          Görevli → not kutusu → Kontrol odası
```

### Ne yaptık

| Dosya | Görevi |
|---|---|
| `Messaging/OutboxMessage.cs` | Giden kutusundaki bir not: tip, nereye gideceği, JSON gövde, ne zaman yazıldı/gönderildi, deneme sayısı |
| `Persistence/OnboardingDbContext.cs` | `outbox_messages` tablosu, `jsonb` gövde, yalnız bekleyenleri kapsayan kısmi indeks |
| `Persistence/Migrations/…_AddOutbox` | Tabloyu kuran üçüncü migration |
| `Applications/ApplicationStore.cs` | `AddAsync` artık başvuru + notları tek `SaveChangesAsync`'te yazıyor |
| `Applications/ApplicationEndpoints.cs` | `CreateApplication` RabbitMQ'yu hiç çağırmıyor; notu hazırlayıp başvuruyla kaydediyor |
| `Messaging/OutboxRelay.cs` | Görevli: her saniye bekleyen notları alıp RabbitMQ'ya taşıyor |
| `Messaging/RabbitMqPublisher.cs` | `PublishRawAsync`: hazır JSON metnini gönderiyor; tek çağıranı artık görevli |

### Denemede ne gördük

| Senaryo | 1.1 | 1.2 |
|---|---|---|
| Normal | Başvuru `201`, mesaj hemen | Başvuru `201`, not ~1 sn içinde taşındı |
| **RabbitMQ kapalı** | Müşteri `500`, başvuru kaydedildi, **not kayboldu** | Müşteri **`201`** (8-89 ms), not çekmecede bekledi; RabbitMQ gelince 6 sn içinde taşındı, 3 KYC de tamamlandı |
| İki Onboarding kopyası, aynı anda 40 başvuru | — | Görevliler işi 20/20 böldü; 40 başvurunun her biri Compliance'ta **tam bir kez** işlendi |

### Kavramlar

**Neden tek transaction?** Bir veritabanı transaction'ı "ya hep ya hiç" demektir. Başvuru ve not **aynı veritabanında** olduğu için tek bir transaction'a sığıyor. 1.1'de ise biri PostgreSQL'e, öteki RabbitMQ'ya gidiyordu; iki farklı sistemi tek bir "ya hep ya hiç" altında birleştirmenin pratik bir yolu yok. Outbox'ın bütün fikri, ikinci yazmayı da **aynı veritabanına** çekmek.

**Görevli neden ayrı?** Endpoint müşteriye hemen cevap dönmeli; RabbitMQ'yu beklememeli. Görevli (`BackgroundService`) HTTP isteklerinden bağımsız döner. RabbitMQ bozuksa yalnız görevli bekler; müşteri hiçbir şey hissetmez.

**`FOR UPDATE SKIP LOCKED`.** Onboarding'den birden çok kopya çalışırsa her kopyanın kendi görevlisi olur. Görevli bekleyen notları okurken onları **kilitler** (`FOR UPDATE`); başka bir görevli kilitli notları **beklemeden atlar** (`SKIP LOCKED`) ve başka notları alır. Denemede iki görevli 40 notu 20/20 paylaştı, hiçbiri iki kez gönderilmedi.

**En az bir kez gönderim (hâlâ geçerli).** Görevli önce notu RabbitMQ'ya gönderir, **sonra** "gönderildi" diye işaretler. İkisinin arasında çökerse not tekrar gönderilir. Outbox **kaybolmayı** çözer, **tekrarı** çözmez. Not kimliği her gönderimde aynı (`MessageId`), bu yüzden alıcı tekrarı fark edebilir. Bunu Compliance'ta 1.3'te çözeceğiz (idempotent alıcı).

**Sıra.** Görevli notları yazılma sırasıyla alıyor ve bir not başarısız olursa o turda sonrakileri denemiyor. Böylece eski bir not gitmeden yenisi gitmiyor. (İki görevli varken sıra **genel olarak** garanti değil; her biri kendi aldığı grubu sırayla gönderiyor.)

**Kısmi indeks.** Tablo zamanla gönderilmiş notlarla dolacak. Görevli her saniye "gönderilmemiş notlar" diye sorduğu için indeks yalnız `sent_at IS NULL` satırları kapsıyor: küçük ve hızlı kalıyor. Gönderilmiş notları temizleme (ör. 7 günden eskileri silmek) ileride ayrı bir iş olacak.

**Bedeli: biraz gecikme.** Not artık hemen değil, görevlinin bir sonraki turunda (en fazla ~1 sn sonra) gidiyor. Aralığı kısaltmak gecikmeyi azaltır ama veritabanına daha sık sorgu atar.

### Dene

```powershell
docker compose up -d --build onboarding

# Bir başvuru gönder ve giden kutusuna bak
$json = '{"firstName":"Ayşe","lastName":"Yılmaz","nationalId":"10000000146","email":"ayse@ornek.com","phone":"5321234567","channel":"MOBILE"}'
$b = Invoke-RestMethod -Method Post http://127.0.0.1:5101/api/v1/applications -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
docker compose exec postgres psql -U ygzbank_admin -d onboarding -c "SELECT type, occurred_at, sent_at, attempts, last_error FROM outbox_messages ORDER BY occurred_at DESC LIMIT 5;"

# RabbitMQ'yu durdur, başvuru gönder: 201 alırsın, not sent_at boş bekler
docker compose stop rabbitmq
Invoke-RestMethod -Method Post http://127.0.0.1:5101/api/v1/applications -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
docker compose exec postgres psql -U ygzbank_admin -d onboarding -c "SELECT type, sent_at, attempts, last_error FROM outbox_messages WHERE sent_at IS NULL;"
docker compose logs onboarding --tail 5

# RabbitMQ'yu aç, birkaç saniye sonra tekrar bak: sent_at dolmuş olmalı
docker compose start rabbitmq
docker compose logs compliance --tail 5
```

### Kendi cümlelerinle anlat

1. 1.1'deki dual write sorunu outbox ile neden ortadan kalktı?
2. Görevli notu RabbitMQ'ya gönderdikten sonra, "gönderildi" diye işaretleyemeden çökerse ne olur? Bu sorunu kim çözmeli?
3. `SKIP LOCKED` olmasaydı, iki Onboarding kopyası çalışırken ne olabilirdi?
4. Outbox'ın bedeli ne? Neyi kazandık, neyi verdik?
5. Kısmi indeks (`WHERE sent_at IS NULL`) neden normal indeksten daha uygun?

---

## Aşama 1 · Adım 1.3: KYC sonucunun geri dönmesi

> Plan değişikliği: Önceki planda 1.3'te üç konu vardı. Daha sade olsun diye bölündü: **1.3** sonucun geri dönmesi ve tekrar gelen sonuç, **1.4** yeniden deneme ve dead-letter, **1.5** Kafka.

### Sade hâli

Kontrol odası işini bitirince başvuru masasına **ters yönde** bir not bırakıyor: "şu başvurunun sonucu: geçti / geçmedi". Başvuru masasının ikinci görevlisi notu alıp dolaptaki başvurunun durumunu güncelliyor.

```
Başvuru masası ──"kontrol et"──> not kutusu ──> Kontrol odası
      ↑                                              │
      └──── görevli 2 <── not kutusu <──"sonuç: geçti"┘
```

Tek kural: **aynı sonuç notu iki kez gelebilir**, ikincisi hiçbir şeyi bozmamalı. Başvuru masası bunu basit bir kuralla sağlıyor: "Yalnız henüz sonucu gelmemiş (`Submitted`) bir başvurunun durumunu değiştiririm."

### Ne yaptık

| Dosya | Görevi |
|---|---|
| `infra/rabbitmq/init.sh` | Ters yön: `ygzbank.onboarding` exchange'i, `onboarding.kyc-result` kuyruğu; yetkiler iki yönü kapsıyor |
| `Compliance/Kyc/KycCompleted.cs` | Sonuç mesajı (`kyc.completed.v1`): başvuru kimliği, sonuç, zaman. Kişisel veri yok |
| `Compliance/Kyc/KycCheckConsumer.cs` | Önce sonucu gönder, **sonra** komutu onayla; sonucun kimliği komutun kimliğinden türetiliyor |
| `Onboarding/Applications/OnboardingApplication.cs` | `ApplicationStatuses`: `Submitted` → `KycPassed` / `KycRejected` |
| `Onboarding/Applications/ApplicationStore.cs` | `ApplyKycResultAsync`: koşullu tek `UPDATE` |
| `Onboarding/Messaging/KycResultConsumer.cs` | İkinci görevli: sonuçları alır, uygular, tekrarı yok sayar |
| `Onboarding/Messaging/RabbitMqConnectionFactory.cs` | Bağlantı ayarları tek yerde (gönderen ve okuyan ayrı bağlantı) |

### Denemede ne gördük

| Senaryo | Sonuç |
|---|---|
| Normal | Başvuru önce `Submitted`; birkaç saniye sonra `KycPassed` (TCKN 9 ile başlayan: `KycRejected`) |
| Aynı başvuruya 4 sonuç: elle `Passed`, aynısı tekrar, çelişen `Rejected`, Compliance'ın gerçek sonucu | **Yalnız ilki uygulandı**; diğer üçü "zaten uygulanmış" diye yok sayıldı |

### Kavramlar

**Neden önce sonucu gönder, sonra onayla?** Compliance'ın iki işi var: sonucu göndermek ve komutu onaylamak (ack). Hangi sırayla?
- **Önce onay, sonra sonuç:** Onaydan sonra çökerse komut silinmiştir, sonuç hiç gitmez. Başvuru sonsuza dek `Submitted` kalır. **Kayıp.**
- **Önce sonuç, sonra onay:** Sonuçtan sonra çökerse komut geri gelir, KYC tekrar yapılır, sonuç **ikinci kez** gider. **Tekrar** var, ama kayıp yok.

Tekrarı çözmek kaybı çözmekten çok daha kolay. Dağıtık sistemlerde genel kural: **"en fazla bir kez" yerine "en az bir kez" seç, tekrarı alıcıda çöz.**

**Compliance neden outbox kullanmıyor?** Veritabanı yok. Ama gerek de yok: gelen komut, onaylanana kadar kuyrukta duruyor. Yani komutun kendisi bir "giden kutusu" gibi davranıyor: iş bitmeden silinmiyor.

**İdempotent alıcı.** Aynı mesajı bir kez ya da on kez işlemek **aynı sonucu** vermeli. Onboarding bunu durum kuralıyla sağlıyor:

```sql
UPDATE applications SET status = 'KycPassed'
WHERE id = @id AND status = 'Submitted'
```

İlk sonuç 1 satırı günceller. Sonrakiler 0 satır günceller, çünkü başvuru artık `Submitted` değil. Kod "0 satır" görünce bunun bir tekrar olduğunu anlıyor, yok sayıyor ve mesajı **onaylıyor**. Onaylamasaydı mesaj sonsuza dek geri gelirdi.

**Neden tek komut, "oku-değiştir-kaydet" değil?** İki tekrar mesaj aynı anda gelirse ikisi de "Submitted" okur ve ikisi de günceller (race condition). Koşul veritabanının içinde, tek bir komutta kontrol edildiği için yalnız biri kazanır. 0.4'teki benzersiz indeks dersinin aynısı: **kuralı veritabanı uygulasın.**

**Deterministik mesaj kimliği.** Compliance, sonucun kimliğini rastgele değil, onu doğuran komutun kimliğinden türetiyor (`kyc-result:<komut kimliği>`). Aynı komut iki kez işlenirse iki sonucun kimliği de aynı oluyor; loglarda tekrar hemen görülüyor. Doğal bir durum kuralı olmayan işlerde bu kimlik bir **inbox** tablosunda tutulur: işlenen her mesajın kimliği iş verisiyle aynı transaction'da kaydedilir, aynı kimlik ikinci kez gelirse atlanır. Bizde durum kuralı yettiği için ayrı tablo eklemedik.

**İlk gelen kazanır (bilinçli bir seçim).** Denemede çelişen bir sonuç (`Rejected`) da yok sayıldı. Gerçek hayatta bu bir karar konusudur: KYC sonucu sonradan değişebilir mi (ör. itiraz, manuel inceleme)? Değişebilirse durum makinesine yeni geçişler (`KycPassed` → `ManualReview`) eklenir. Şimdilik "bir başvurunun tek bir KYC sonucu olur" kuralıyla ilerliyoruz.

**Sonuç mesajında kişisel veri yok.** Onboarding başvuruyu kimliğinden buluyor; TCKN ve ad soyadı geri göndermeye gerek yok. Gerekmeyen veri gönderilmez.

**Ayrı bağlantı, ayrı kanal.** Onboarding'de gönderen (OutboxRelay) ve okuyan (KycResultConsumer) ayrı bağlantı kullanıyor. Compliance'ta okuma ve sonucu gönderme ayrı kanallarda. RabbitMQ çok hızlı gönderen bir bağlantıyı yavaşlatabilir; aynı bağlantıdaki okuma da yavaşlamasın.

### Dene

```powershell
docker compose up -d --build onboarding compliance

# Bir başvuru gönder; durumu hemen ve birkaç saniye sonra sorgula
$json = '{"firstName":"Ayşe","lastName":"Yılmaz","nationalId":"10000000146","email":"ayse@ornek.com","phone":"5321234567","channel":"MOBILE"}'
$b = Invoke-RestMethod -Method Post http://127.0.0.1:5101/api/v1/applications -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($json))
(Invoke-RestMethod "http://127.0.0.1:5101/api/v1/applications/$($b.id)").status   # Submitted
Start-Sleep 6
(Invoke-RestMethod "http://127.0.0.1:5101/api/v1/applications/$($b.id)").status   # KycPassed

# Onboarding'in sonuç görevlisinin logu
docker compose logs onboarding --tail 10 | Select-String "KYC sonucu"

# Tekrar gelen sonucu kendin dene: RabbitMQ yönetim arayüzü (http://127.0.0.1:15672)
# Exchanges > ygzbank.onboarding > Publish message
#   Routing key: kyc.completed
#   Properties:  type = kyc.completed.v1   message_id = deneme-1
#   Payload:     {"applicationId":"<başvuru id>","outcome":"Rejected","checkedAt":"2026-10-17T10:00:00Z"}
# Logda "zaten uygulanmış ... yok sayıldı" görmelisin; durum değişmez.
```

### Kendi cümlelerinle anlat

1. Compliance neden önce sonucu gönderip sonra komutu onaylıyor? Ters sırada ne kaybedilirdi?
2. "İdempotent alıcı" ne demek? Onboarding bunu nasıl sağlıyor?
3. Tekrar gelen bir sonuç mesajını Onboarding neden reddetmiyor da onaylıyor?
4. Durum güncellemesi neden "önce oku, sonra kaydet" yerine tek bir koşullu `UPDATE` ile yapılıyor?
5. Sonuç mesajının kimliğini neden rastgele değil de komutun kimliğinden türetiyoruz?

### Sıradaki adım (1.4)

Sürekli başarısız olan mesajlar. Şu an bozuk bir not doğrudan atılıyor (kayboluyor), geçici hatada ise not hemen ve sınırsıza yakın kez tekrar deneniyor. 1.4'te bekleyerek yeniden deneme ve işlenemeyen notların incelenmek üzere ayrıldığı **dead-letter** kuyruğu gelecek.
