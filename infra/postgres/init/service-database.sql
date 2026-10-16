-- =============================================================================
-- Bir servisin veritabanı ve kullanıcısı (tüm servisler için ortak betik)
-- -----------------------------------------------------------------------------
-- "Database per service": her microservice'in KENDİ veritabanı ve KENDİ
-- kullanıcısı olur. Onboarding'in kullanıcısı Customer'ın veritabanına
-- bağlanamaz, tersi de geçerli.
-- Neden? Servisler birbirinin tablolarına doğrudan erişirse, bir servisin şema
-- değişikliği ötekini habersizce bozar ve servisler artık bağımsız değildir.
--
-- 0.3'te bu betik yalnız Onboarding'e özeldi (onboarding.sql). 0.4'te Customer
-- gelince aynı kodu kopyalamak yerine betiği değişkenli hâle getirdik. Hangi
-- servis için çalışacağını psql'e verilen üç değişken belirler:
--   psql -v db_name=customer -v app_user=customer_app -v password_env=CUSTOMER_DB_PASSWORD -f service-database.sql
--
-- Bu dosya her "docker compose up"ta postgres-init işi tarafından çalıştırılır.
-- Bu yüzden IDEMPOTENT yazıldı: kaç kez çalışırsa çalışsın sonuç aynıdır.
--
-- Bu bir psql betiği. "\" ile başlayan satırlar SQL değil, psql komutudur.
-- =============================================================================

-- Herhangi bir satır hata verirse betiği durdur ve hata koduyla çık.
-- Böylece compose, init işinin başarısız olduğunu anlar ve servisleri başlatmaz.
\set ON_ERROR_STOP on

-- Parolayı, adı password_env değişkeninde verilen ortam değişkeninden oku.
-- Parolayı komut satırında (-v ...) verseydik, container içinde süreç listesine
-- bakan herkes görebilirdi; ortam değişkeninin yalnız ADINI veriyoruz.
\getenv app_password :password_env

-- Ortam değişkeni tanımlı değilse açık bir mesajla ve HATA KODUYLA dur. Boş
-- parolalı kullanıcı oluşturmaktansa hiç oluşturmamak iyidir (fail closed).
-- Not: psql'in "\quit" komutu çıkış kodu almaz, her zaman 0 (başarılı) ile
-- çıkar; compose da işi başarılı sanıp servisleri başlatırdı (denemede
-- yakalandı). Bu yüzden bilinçli bir SQL hatası fırlatıyoruz: ON_ERROR_STOP
-- sayesinde psql hata koduyla (3) çıkar.
-- \if :{?degisken}: "bu psql değişkeni tanımlı mı?"
\if :{?app_password}
\else
  -- Hata mesajına eksik ortam değişkeninin ADINI koy (değeri zaten yok).
  SELECT format('DO $x$ BEGIN RAISE EXCEPTION %L; END $x$',
                :'password_env' || ' ortam degiskeni tanimli degil')
  \gexec
\endif

-- :'degisken' değeri SQL metni olarak güvenle tırnaklar (SQL injection'a karşı).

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

-- 3) Veritabanı yoksa oluştur. Sahibi servis kullanıcısı: kendi veritabanında
--    tablo oluşturabilir (migration), başkasınınkinde hiçbir şey yapamaz.
SELECT format('CREATE DATABASE %I OWNER %I', :'db_name', :'app_user')
WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname = :'db_name')
\gexec

-- 4) PostgreSQL varsayılan olarak HERKESE (PUBLIC) her veritabanına bağlanma
--    izni verir. Bunu kaldırıyoruz: artık yalnız sahibi ve yönetici
--    bağlanabilir. En az yetki ilkesi.
SELECT format('REVOKE ALL ON DATABASE %I FROM PUBLIC', :'db_name')
\gexec

-- Hangi servis için çalıştığını loga yaz (parolayı DEĞİL).
\echo 'Hazir: veritabani=' :db_name ' kullanici=' :app_user
