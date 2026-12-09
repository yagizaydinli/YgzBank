# YgzBank

> 🇬🇧 English: [README.md](README.md)

## Mimari (güncel durum)

> **Şu an buradayız:** Aşama 1 · Adım 1.3 tamamlandı. KYC komutu outbox üzerinden Compliance'a gidiyor; Compliance sonucu **ters yönde** geri bildiriyor,
> Onboarding başvuru durumunu günceliyor (`Submitted` → `KycPassed` / `KycRejected`). Aynı sonuç tekrar gelirse yok sayılıyor.
> Yeşil = çalışıyor · Gri kesikli = planlandı (henüz kod yok)

```mermaid
flowchart LR
  subgraph Istemciler[İstemciler]
    RN[React Native<br/>Müşteri uygulaması]
    WEB[React Web<br/>Şube personeli]
  end

  subgraph Kenar[Kenar katmanı]
    MBFF[Mobile BFF<br/>rate limiting]
    BBFF[Branch BFF<br/>cookie oturumu]
  end

  subgraph Servisler[Microservice'ler]
    OB[Onboarding]
    CMP[Compliance<br/>KYC / AML]
    ACC[Account]
    CRM[Customer / CRM]
    NTF[Notification]
  end

  subgraph Altyapi[Altyapı - docker compose]
    PG[(PostgreSQL)]
    RMQ[[RabbitMQ<br/>komut kuyrukları]]
    K[[Kafka<br/>olay akışı]]
    R[(Redis)]
    KC[Keycloak]
  end

  RN --> MBFF
  WEB --> BBFF
  MBFF --> OB
  BBFF --> OB
  BBFF --> CRM
  MBFF --> KC
  BBFF --> KC
  MBFF --> R
  BBFF --> R
  OB -->|"KYC komutu: outbox → görevli (kyc.check)"| RMQ -->|"compliance.kyc-check"| CMP
  CMP -->|"KYC sonucu (kyc.completed)"| RMQ -->|"onboarding.kyc-result"| OB
  OB -->|olaylar| K
  K --> ACC
  K --> CRM
  K --> NTF
  OB -->|onboarding DB| PG
  ACC --> PG
  CRM -->|customer DB| PG
  CRM ==>|"HTTP + zaman aşımı / retry / devre kesici"| OB
  DEV([Sen: curl / .http]) -->|"HTTP :5101"| OB
  DEV -->|"HTTP :5102"| CRM
  MIG[/migrator'lar<br/>tek seferlik işler/] -.->|şema| PG

  classDef calisiyor fill:#d7f0dd,stroke:#1f7a3f,color:#14211f;
  classDef planli fill:#f2f4f5,stroke:#9aa5a8,stroke-dasharray:4 3,color:#5b6b68;
  class PG,OB,CRM,CMP,RMQ,DEV,MIG calisiyor;
  class RN,WEB,MBFF,BBFF,ACC,NTF,K,R,KC planli;
```

**Her teknoloji neden var:**

| Parça | Gerçek ihtiyaç |
|---|---|
| Microservice'ler | Her iş alanının (başvuru, uyum, hesap, müşteri, bildirim) kendi verisi ve kendi ölçeklenmesi |
| RabbitMQ | KYC/AML kontrolü ve bildirim gönderimi gibi **işler**: tek işçi alır, gecikmeli retry, dead-letter |
| Kafka | "Hesap açıldı" gibi **olaylar**: birden çok servis bağımsız okur, gerekirse baştan tekrar okur |
| Redis | Idempotency, rate limit sayaçları, Müşteri 360 önbelleği, TTL'li OTP, BFF oturumu |
| Keycloak | Kimlik doğrulama (OIDC, PKCE) ve rol/izin bazlı yetkilendirme |
| BFF'ler | İstemci türüne göre güvenlik sınırı: mobil internete açık, şube kurum içi |

## Senaryolar

1. **Hesap açılışı:** Başvuru → KYC → AML → müşteri kaydı → hesap açma → CRM. Kanal: mobil veya şube.
2. **Müşteri 360:** Şube personeli müşterinin tüm bilgisini tek ekranda görür.
3. **Hesap ve defter:** Açılan hesaplar ve bakiyeleri.

## Öğrenme rotası

| Aşama | Konu | Durum |
|---|---|---|
| 0 | Temel: 0.1 iskelet ✅ · 0.2 Onboarding servisi ✅ · 0.3 PostgreSQL'e kalıcılık ✅ · 0.4 Customer servisi ve servisler arası HTTP ✅ · 0.5 Dayanıklılık: zaman aşımı, retry, devre kesici ✅ | ✅ Tamamlandı |
| 1 | Mesajlaşma: 1.1 RabbitMQ ile KYC komutu ✅ · 1.2 Transactional outbox ✅ · 1.3 KYC sonucunun geri dönmesi, idempotent alıcı ✅ · 1.4 Retry ve dead-letter · 1.5 Kafka ile olaylar ve Customer'ın kendi kopyası | 🟡 Sürüyor |
| 2 | Redis: idempotency, cache-aside, OTP | ⚪ |
| 3 | Güvenlik: Keycloak, JWT, roller, kaynak bazlı yetki, secret, PII | ⚪ |
| 4 | BFF'ler ve rate limiting | ⚪ |
| 5 | Saga ve uçtan uca izleme (OpenTelemetry) | ⚪ |
| 6 | React web (şube) | ⚪ |
| 7 | React Native (müşteri) | ⚪ |

Güvenli kodlama ayrı bir aşama değil; her adımın içinde. Ayrıntılı anlatım: [docs/OGRENME_REHBERI.md](docs/OGRENME_REHBERI.md)

Kodu çalışırken adım adım izlemek (VS Code, breakpoint): [docs/DEBUG.md](docs/DEBUG.md)

Hangi sınıfın hangi metodu ne yapıyor, istek hangi sırayla akıyor: [Kod Haritası](https://claude.ai/artifact/SCeNb37s2BhPYjJ3LD6CWY) (kaynağı: [docs/kod-haritasi.html](docs/kod-haritasi.html))

## Çalıştırma

İlk kez (yalnız bir kere):

```powershell
Copy-Item .env.example .env
# .env içindeki POSTGRES_PASSWORD değerini değiştir
```

Ortamı başlat (kod değiştiyse `--build` image'ı yeniden derler), durumu gör, durdur:

```powershell
docker compose up -d --build
docker compose ps
docker compose down
```

| Servis | Adres | Not |
|---|---|---|
| Onboarding | http://127.0.0.1:5101 | `GET /health/live`, `GET /health/ready`, `POST /api/v1/applications`, `GET /api/v1/applications/{id}`, `POST /api/v1/applications/search`. Örnekler: [Onboarding.http](src/Onboarding/Onboarding.Api/Onboarding.http) |
| Customer | http://127.0.0.1:5102 | `GET /health/live`, `GET /health/ready`, `POST /api/v1/customers`, `GET /api/v1/customers/{id}`, `GET /api/v1/customers/{id}/overview`. Örnekler: [Customer.http](src/Customer/Customer.Api/Customer.http) |
| Compliance | (port yok) | Arka plan işçisi; `compliance.kyc-check` kuyruğunu dinler. Ölçeklemek: `docker compose up -d --scale compliance=2` |
| RabbitMQ yönetim arayüzü | http://127.0.0.1:15672 | `RABBITMQ_ADMIN_USER` / `RABBITMQ_ADMIN_PASSWORD` (`.env`). Mesaj portu 127.0.0.1:5672 (yalnız VS Code ile debug için) |
| PostgreSQL | 127.0.0.1:5432 | Yönetici ve servis parolaları `.env` içinde |

`docker compose up` her seferinde şu sırayla çalışır:

```
postgres (healthy) → postgres-init (DB'ler ve kullanıcılar, biter) ─┬→ onboarding-migrator (biter) ─┐
                                                                 └→ customer-migrator (biter)   → customer
rabbitmq (healthy) → rabbitmq-init (vhost, exchange, kuyruk, kullanıcılar, biter) ─┬──────────────┴→ onboarding
                                                                                   └→ compliance
```

Customer, Onboarding'i **beklemez**: biri kapalıyken öteki açılabilir. `postgres-init` ve migrator'lar tek seferlik işlerdir; `docker compose ps -a` içinde `Exited (0)` görünmeleri normaldir.

Yeni bir migration eklemek (model değişince):

```powershell
dotnet tool restore
dotnet ef migrations add MigrationAdi --project src/Onboarding/Onboarding.Api --output-dir Persistence/Migrations
# Customer için: --project src/Customer/Customer.Api
docker compose up -d --build
```

`docker compose down -v` volume'leri de siler, yani **tüm veritabanı verisi gider**.

## Kurallar

- Her kod satırının Türkçe açıklaması olur: ne yaptığı ve neden.
- Yeni bir altyapı ancak gerçekten ihtiyaç duyulduğu adımda eklenir.
- Parolalar koda ve compose dosyasına yazılmaz; `.env` git'e girmez.
- Portlar yalnız `127.0.0.1`'e açılır.
- Container'lar root olmayan kullanıcıyla çalışır.
- Her servisin kendi veritabanı ve kendi kullanıcısı vardır; başka servisin veritabanına bağlanamaz.
- Migration uygulama açılışında değil, ayrı bir iş (migrator) olarak çalışır.
- NuGet paketleri tam sürümle sabitlenir; açık kaynak lisanslı ve en az iki haftalık sürümler seçilir.
- Kişisel veri (TCKN, e-posta, telefon) loglanmaz; cevaplarda yalnız gerekiyorsa ve maskeli döner. Adrese (URL) de yazılmaz.
- Servisler birbirinin kodunu referans almaz; yalnız HTTP/JSON ya da mesaj sözleşmesiyle (tip adı + JSON, ör. `kyc.check.v1`) konuşur.
- Kuyruk/exchange'i servisler değil init işi kurar; servis kullanıcıları yalnız yazar ya da yalnız okur.
- Yalnız açık kaynak lisanslı araç ve paket kullanılır.
- Her adımda bu diyagram ve rota tablosu güncellenir.
