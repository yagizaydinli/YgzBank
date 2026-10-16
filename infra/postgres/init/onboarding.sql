-- =============================================================================
-- Onboarding servisinin veritabanı ve kullanıcısı
-- -----------------------------------------------------------------------------
-- "Database per service": her microservice'in KENDİ veritabanı ve KENDİ
-- kullanıcısı olur. Onboarding'in kullanıcısı yalnız "onboarding" veritabanına
-- bağlanabilir; ileride gelecek Customer servisinin verisini okuyamaz.
-- Neden? Servisler birbirinin tablolarına doğrudan erişirse, bir servisin şema
-- değişikliği ötekini habersizce bozar ve servisler artık bağımsız değildir.
--
-- Bu dosya her "docker compose up"ta postgres-init işi tarafından çalıştırılır.
-- Bu yüzden IDEMPOTENT yazıldı: kaç kez çalışırsa çalışsın sonuç aynıdır.
-- Var olanı yeniden oluşturmaya çalışıp hata vermez.
--
-- Bu bir psql betiği. "\" ile başlayan satırlar SQL değil, psql komutudur.
-- =============================================================================

-- Herhangi bir satır hata verirse betiği durdur ve hata koduyla çık.
-- Böylece compose, init işinin başarısız olduğunu anlar ve servisi başlatmaz.
\set ON_ERROR_STOP on

-- Değişkenler. :'degisken' sözdizimi değeri SQL metni olarak güvenle
-- tırnaklar (SQL injection'a karşı); :"degisken" ise tanımlayıcı (isim) olarak.
\set db_name onboarding
\set app_user onboarding_app

-- Parolayı ortam değişkeninden oku. Komut satırında (-v ...) verseydik,
-- container içinde süreç listesine bakan herkes görebilirdi.
\getenv app_password ONBOARDING_DB_PASSWORD

-- 1) Kullanıcı (PostgreSQL'de "rol") yoksa oluştur.
--    PostgreSQL'de "CREATE ROLE IF NOT EXISTS" yok. Bu yüzden komutu bir SELECT
--    ile metin olarak üretiyoruz; rol zaten varsa WHERE koşulu satır döndürmez
--    ve hiçbir şey çalışmaz. \gexec: SELECT'in döndürdüğü metni komut olarak çalıştırır.
--    format(): %I tanımlayıcıyı, %L metni güvenle tırnaklar.
SELECT format('CREATE ROLE %I LOGIN PASSWORD %L', :'app_user', :'app_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = :'app_user')
\gexec

-- 2) Parolayı her çalıştırmada .env'deki değere eşitle.
--    Parolayı değiştirmek (rotate) için .env'yi güncelleyip "docker compose up"
--    demek yeterli olsun.
SELECT format('ALTER ROLE %I WITH LOGIN PASSWORD %L', :'app_user', :'app_password')
\gexec

-- 3) Veritabanı yoksa oluştur. Sahibi uygulama kullanıcısı: kendi
--    veritabanında tablo oluşturabilir (migration), başkasınınkinde hiçbir şey yapamaz.
SELECT format('CREATE DATABASE %I OWNER %I', :'db_name', :'app_user')
WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname = :'db_name')
\gexec

-- 4) PostgreSQL varsayılan olarak HERKESE (PUBLIC) her veritabanına bağlanma
--    izni verir. Bunu kaldırıyoruz: artık yalnız sahibi (onboarding_app) ve
--    yönetici bağlanabilir. En az yetki ilkesi.
SELECT format('REVOKE ALL ON DATABASE %I FROM PUBLIC', :'db_name')
\gexec
