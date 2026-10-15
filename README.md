# YgzBank

## Mimari (güncel durum)

> **Şu an buradayız:** Aşama 0 · Adım 0.2 tamamlandı. Onboarding servisi container'da çalışıyor,
> veriyi şimdilik **bellekte** tutuyor (PostgreSQL bağlantısı 0.3'te).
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
  OB -->|KYC komutu| RMQ --> CMP
  OB -->|olaylar| K
  K --> ACC
  K --> CRM
  K --> NTF
  OB -.->|0.3| PG
  ACC --> PG
  CRM --> PG
  DEV([Sen: curl / .http]) -->|"HTTP :5101"| OB

  classDef calisiyor fill:#d7f0dd,stroke:#1f7a3f,color:#14211f;
  classDef planli fill:#f2f4f5,stroke:#9aa5a8,stroke-dasharray:4 3,color:#5b6b68;
  class PG,OB,DEV calisiyor;
  class RN,WEB,MBFF,BBFF,CMP,ACC,CRM,NTF,RMQ,K,R,KC planli;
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
| 0 | Temel: 0.1 iskelet ✅ · 0.2 Onboarding servisi ✅ · 0.3 PostgreSQL'e kalıcılık · 0.4 Customer servisi ve servisler arası HTTP | 🟡 Sürüyor |
| 1 | Mesajlaşma: RabbitMQ, Kafka, outbox | ⚪ |
| 2 | Redis: idempotency, cache-aside, OTP | ⚪ |
| 3 | Güvenlik: Keycloak, JWT, roller, kaynak bazlı yetki, secret, PII | ⚪ |
| 4 | BFF'ler ve rate limiting | ⚪ |
| 5 | Saga ve uçtan uca izleme (OpenTelemetry) | ⚪ |
| 6 | React web (şube) | ⚪ |
| 7 | React Native (müşteri) | ⚪ |

Güvenli kodlama ayrı bir aşama değil; her adımın içinde. Ayrıntılı anlatım: [docs/OGRENME_REHBERI.md](docs/OGRENME_REHBERI.md)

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
| Onboarding | http://127.0.0.1:5101 | `GET /health`, `POST /api/v1/applications`, `GET /api/v1/applications/{id}`. Örnekler: [Onboarding.http](src/Onboarding/Onboarding.Api/Onboarding.http) |
| PostgreSQL | 127.0.0.1:5432 | Kullanıcı ve parola `.env` içinde |

`docker compose down -v` volume'leri de siler, yani **tüm veritabanı verisi gider**.

## Kurallar

- Her kod satırının Türkçe açıklaması olur: ne yaptığı ve neden.
- Yeni bir altyapı ancak gerçekten ihtiyaç duyulduğu adımda eklenir.
- Parolalar koda ve compose dosyasına yazılmaz; `.env` git'e girmez.
- Portlar yalnız `127.0.0.1`'e açılır.
- Container'lar root olmayan kullanıcıyla çalışır.
- Kişisel veri (TCKN, e-posta, telefon) loglanmaz; cevaplarda yalnız gerekiyorsa ve maskeli döner.
- Yalnız açık kaynak lisanslı araç ve paket kullanılır.
- Her adımda bu diyagram ve rota tablosu güncellenir.
