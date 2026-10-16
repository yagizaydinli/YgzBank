#!/bin/sh
# =============================================================================
# RabbitMQ topolojisi ve kullanıcıları (tek seferlik init işi)
# -----------------------------------------------------------------------------
# postgres-init ile aynı fikir: altyapıyı uygulama kodu değil, ayrı ve
# idempotent bir iş kurar. RabbitMQ'nun yönetim HTTP API'sine curl ile istek
# atıyoruz. PUT istekleri "yoksa oluştur, varsa aynı bırak" anlamına gelir;
# bu yüzden betik her "docker compose up"ta güvenle tekrar çalışabilir.
#
# Neden kuyrukları servisler kendileri oluşturmuyor?
#   - Servis kullanıcılarına kuyruk/exchange OLUŞTURMA yetkisi vermek
#     gerekirdi. Onboarding yalnız mesaj BIRAKABİLMELİ, Compliance yalnız
#     OKUYABİLMELİ (en az yetki ilkesi).
#   - Topoloji tek yerde, kod gibi okunabilir ve sürümlenir.
#
# Kurulan yapı:
#
#   Onboarding --(kyc.check)--> [exchange: ygzbank.compliance] --> [kuyruk: compliance.kyc-check] --> Compliance
#
# Gerekli ortam değişkenleri compose'tan gelir; parolalar .env'de.
# =============================================================================

# Herhangi bir komut hata verirse dur (çıkış kodu 0 olmaz; compose servisleri başlatmaz).
set -e

# Yönetim API'sinin adresi: compose ağında servis adı + yönetim portu.
API="http://rabbitmq:15672/api"

# Sanal host (vhost): RabbitMQ içinde ayrı bir "alan". YgzBank'in exchange
# ve kuyrukları bu alanda; kullanıcı yetkileri de vhost bazında verilir.
VHOST="ygzbank"

# Yönetim API'sine yönetici olarak istek atan yardımcı fonksiyon.
#   $1 = HTTP metodu, $2 = adres (API'ye göre), $3 = JSON gövde
# -f: HTTP hata kodunda (4xx/5xx) curl hata koduyla çıkar, set -e de betiği durdurur.
# -sS: ilerleme çubuğunu gizle ama hata mesajlarını göster.
# Parolalar komut satırında değil, -u ile ve yalnız bu container içinde.
api() {
  curl -fsS -u "$RABBITMQ_ADMIN_USER:$RABBITMQ_ADMIN_PASSWORD" \
    -X "$1" -H "content-type: application/json" \
    "$API/$2" -d "$3" -o /dev/null
}

echo "1) vhost: $VHOST"
api PUT "vhosts/$VHOST" '{}'

echo "2) yoneticiye vhost yetkisi"
api PUT "permissions/$VHOST/$RABBITMQ_ADMIN_USER" '{"configure":".*","write":".*","read":".*"}'

# Exchange: mesajların bırakıldığı "posta sıralama merkezi". Gönderen kuyruğu
# bilmez; mesajı exchange'e bir "routing key" (adres etiketi) ile bırakır.
# "direct": routing key'i birebir eşleşen kuyruğa iletir.
# durable: RabbitMQ yeniden başlasa da exchange tanımı kalır.
echo "3) exchange: ygzbank.compliance (direct)"
api PUT "exchanges/$VHOST/ygzbank.compliance" '{"type":"direct","durable":true}'

# Kuyruk: mesajların, işlenene kadar beklediği yer.
# quorum: RabbitMQ 4'te önerilen dayanıklı kuyruk türü. Mesajları diske yazar
# ve (çok düğümlü kurulumda) birden çok düğüme kopyalar. Ayrıca bir mesaj
# defalarca başarısız olursa onu sonsuza dek yeniden vermez (delivery-limit).
echo "4) kuyruk: compliance.kyc-check (quorum)"
api PUT "queues/$VHOST/compliance.kyc-check" '{"durable":true,"arguments":{"x-queue-type":"quorum"}}'

# Bağlama (binding): "exchange'e kyc.check etiketiyle gelen mesajı bu kuyruğa koy".
# Aynı bağlamayı tekrar POST etmek kopya oluşturmaz.
echo "5) baglama: ygzbank.compliance --kyc.check--> compliance.kyc-check"
api POST "bindings/$VHOST/e/ygzbank.compliance/q/compliance.kyc-check" '{"routing_key":"kyc.check"}'

# Servis kullanıcıları. PUT her çalıştırmada parolayı .env'deki değere eşitler
# (parola değiştirmek = .env'i güncelleyip up demek). "tags":"" -> yönetim
# arayüzüne giriş yetkisi YOK.
echo "6) kullanici: onboarding_app"
api PUT "users/onboarding_app" "{\"password\":\"$ONBOARDING_MQ_PASSWORD\",\"tags\":\"\"}"

echo "7) kullanici: compliance_app"
api PUT "users/compliance_app" "{\"password\":\"$COMPLIANCE_MQ_PASSWORD\",\"tags\":\"\"}"

# Yetkiler üç düzenli ifadeyle verilir:
#   configure: exchange/kuyruk oluşturma-silme
#   write:     exchange'e mesaj bırakma
#   read:      kuyruktan mesaj okuma
# "^$" hiçbir şeyle eşleşmez = yetki yok.
#
# Onboarding: yalnız ygzbank.compliance exchange'ine mesaj bırakabilir.
echo "8) yetki: onboarding_app -> yalniz yazma"
api PUT "permissions/$VHOST/onboarding_app" '{"configure":"^$","write":"^ygzbank\\.compliance$","read":"^$"}'

# Compliance: yalnız compliance.kyc-check kuyruğundan okuyabilir.
echo "9) yetki: compliance_app -> yalniz okuma"
api PUT "permissions/$VHOST/compliance_app" '{"configure":"^$","write":"^$","read":"^compliance\\.kyc-check$"}'

echo "RabbitMQ hazir."
