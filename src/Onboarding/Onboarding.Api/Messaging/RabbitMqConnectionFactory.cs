using RabbitMQ.Client;

namespace YgzBank.Onboarding.Api.Messaging;

// -----------------------------------------------------------------------------
// RabbitMQ bağlantı ayarlarını tek yerde kuran yardımcı. (1.3)
//
// 1.3'ten önce yalnız RabbitMqPublisher bağlanıyordu ve ayarlar onun içindeydi.
// Artık KycResultConsumer da bağlanıyor. Aynı ayarları iki yerde tekrar yazmak
// yerine buraya taşıdık: parola nereden okunuyor, hangi vhost, hepsi tek yerde.
//
// Not: Gönderen (publisher) ve okuyan (consumer) AYRI bağlantı kullanıyor.
// RabbitMQ, bir bağlantı çok hızlı mesaj gönderdiğinde onu yavaşlatabilir
// (flow control); aynı bağlantıdaki okuma da yavaşlardı. Ayrı bağlantı bunu önler.
// -----------------------------------------------------------------------------
public static class RabbitMqConnectionFactory
{
    // Yapılandırmadan (Docker'da RabbitMq__* ortam değişkenleri) bir bağlantı
    // fabrikası üretir. clientName, yönetim arayüzünde bağlantının adı olarak görünür.
    public static ConnectionFactory Create(IConfiguration configuration, string clientName) => new()
    {
        HostName = configuration["RabbitMq:Host"] ?? "rabbitmq",
        VirtualHost = configuration["RabbitMq:VirtualHost"] ?? "ygzbank",
        UserName = configuration["RabbitMq:User"]
            ?? throw MissingSetting(configuration, "RabbitMq:User"),
        Password = configuration["RabbitMq:Password"]
            ?? throw MissingSetting(configuration, "RabbitMq:Password"),
        ClientProvidedName = clientName,
        // Bağlantı kurulamazsa sonsuza dek bekleme.
        RequestedConnectionTimeout = TimeSpan.FromSeconds(3),
        // Kurulmuş bağlantı koparsa istemci kendisi yeniden bağlanır ve
        // tüketicileri yeniden kaydeder.
        AutomaticRecoveryEnabled = true,
        NetworkRecoveryInterval = TimeSpan.FromSeconds(5),
    };

    // Eksik ayar hatası: hangi ortamda çalışıldığını ve ayarın nereden gelmesi
    // gerektiğini de söyler (VS Code ile debug sırasında eklendi).
    private static InvalidOperationException MissingSetting(IConfiguration configuration, string key) => new(
        $"{key} yapılandırılmamış (ortam: {configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["DOTNET_ENVIRONMENT"] ?? "Production"}). " +
        "Docker'da: .env ve docker-compose.yml. " +
        "Yerelde: ortam Development olmalı (user secrets yalnız orada okunur) ve scripts/dev-secrets.ps1 çalıştırılmış olmalı.");
}
