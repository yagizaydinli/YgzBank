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

### Sıradaki adım (0.2)

Onboarding servisi: ilk ASP.NET Core projesi, ilk endpoint, Dockerfile ve servisi compose'a ekleme.
