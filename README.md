# YgzBank

## Mimari (güncel durum)

> **Şu an buradayız:** Aşama 0 · Adım 0.1 tamamlandı. Yalnız PostgreSQL çalışıyor.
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
  OB --> PG
  ACC --> PG
  CRM --> PG

  classDef calisiyor fill:#d7f0dd,stroke:#1f7a3f,color:#14211f;
  classDef planli fill:#f2f4f5,stroke:#9aa5a8,stroke-dasharray:4 3,color:#5b6b68;
  class PG calisiyor;
  class RN,WEB,MBFF,BBFF,OB,CMP,ACC,CRM,NTF,RMQ,K,R,KC planli;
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
| 0 | Temel: iskelet, Docker, ilk servisler, servisler arası HTTP | 🟡 Sürüyor (0.1 ✅) |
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

Ortamı başlat, durumu gör, durdur:

```powershell
docker compose up -d
docker compose ps
docker compose down
```

`docker compose down -v` volume'leri de siler, yani **tüm veritabanı verisi gider**.

## Kurallar

- Her kod satırının Türkçe açıklaması olur: ne yaptığı ve neden.
- Yeni bir altyapı ancak gerçekten ihtiyaç duyulduğu adımda eklenir.
- Parolalar koda ve compose dosyasına yazılmaz; `.env` git'e girmez.
- Portlar yalnız `127.0.0.1`'e açılır.
- Yalnız açık kaynak lisanslı araç ve paket kullanılır.
- Her adımda bu diyagram ve rota tablosu güncellenir.
