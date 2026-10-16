// JSON'a çevirme.
using System.Text.Json;
// RabbitMQ istemcisi: ConnectionFactory, IConnection, IChannel, BasicProperties.
using RabbitMQ.Client;

namespace YgzBank.Onboarding.Api.Messaging;

// -----------------------------------------------------------------------------
// RabbitMQ'ya mesaj bırakan sınıf. (1.1)
//
// İki önemli kaynak, iki farklı ömür:
//   - Bağlantı (IConnection): bir TCP bağlantısı + kimlik doğrulama. Açması
//     pahalı. Uygulama boyunca TEK bağlantı açık tutulur. Bu yüzden bu sınıf
//     Singleton olarak kaydedilir.
//   - Kanal (IChannel): bağlantının içindeki hafif sanal yol. Mesajlar kanal
//     üzerinden gider. Bir kanal aynı anda birden çok thread tarafından
//     kullanılmamalı; aşağıda bir kilitle (SemaphoreSlim) sırayla kullanıyoruz.
//
// "Publisher confirm": RabbitMQ'ya "mesajı gerçekten aldın ve kuyruğa yazdın
// mı?" diye sormak. Onay gelmeden "gönderdim" saymıyoruz.
// -----------------------------------------------------------------------------
public sealed class RabbitMqPublisher(IConfiguration configuration, ILogger<RabbitMqPublisher> logger)
    : IAsyncDisposable
{
    // Aynı anda yalnız bir isteğin bağlantı kurmasına ya da kanalı kullanmasına
    // izin veren kilit. SemaphoreSlim(1, 1): içeride en fazla bir kişi.
    private readonly SemaphoreSlim _lock = new(1, 1);

    // İlk mesajda açılır (lazy). Uygulama açılışında RabbitMQ kapalıysa servis
    // yine de açılabilsin, başvuru dışındaki işler (GET) çalışsın.
    private IConnection? _connection;
    private IChannel? _channel;

    // Mesajı JSON'a çevirip exchange'e bırakır ve RabbitMQ'nun onayını bekler.
    public async Task PublishAsync<T>(
        string exchange, string routingKey, string messageType, Guid messageId, T message,
        CancellationToken cancellationToken)
    {
        // Gövde: UTF-8 JSON baytları. camelCase: diğer servislerin okuduğu biçim.
        var body = JsonSerializer.SerializeToUtf8Bytes(message, JsonSerializerOptions.Web);

        // Mesaj başlıkları (properties). Gövdeyi açmadan okunabilen bilgiler.
        var properties = new BasicProperties
        {
            // Benzersiz mesaj kimliği. Alıcı, aynı mesajı ikinci kez alırsa
            // (RabbitMQ "en az bir kez" teslim eder) bununla anlayabilir.
            MessageId = messageId.ToString(),
            // Mesajın tipi ve sürümü (kyc.check.v1).
            Type = messageType,
            ContentType = "application/json",
            // Kalıcı mesaj: RabbitMQ diske yazar, yeniden başlasa da kaybolmaz.
            // (Kuyruğun kendisi de kalıcı olmalı; quorum kuyruk her zaman öyle.)
            DeliveryMode = DeliveryModes.Persistent,
            Timestamp = new AmqpTimestamp(DateTimeOffset.UtcNow.ToUnixTimeSeconds()),
        };

        await _lock.WaitAsync(cancellationToken);
        try
        {
            var channel = await GetChannelAsync(cancellationToken);

            // Mesajı bırak.
            // mandatory: true -> exchange mesajı HİÇBİR kuyruğa yönlendiremezse
            // (ör. bağlama yanlış) RabbitMQ mesajı sessizce çöpe atmak yerine
            // geri gönderir ve istemci hata fırlatır. Kayıp mesajı fark ederiz.
            // Kanal publisher confirm ile açıldığı için bu çağrı, RabbitMQ
            // "aldım" diyene kadar tamamlanmaz; reddederse hata fırlatır.
            await channel.BasicPublishAsync(
                exchange, routingKey, mandatory: true, basicProperties: properties, body: body,
                cancellationToken: cancellationToken);
        }
        finally
        {
            _lock.Release();
        }

        logger.LogInformation(
            "Mesaj gönderildi. Type={MessageType} MessageId={MessageId}", messageType, messageId);
    }

    // Bağlantı ve kanal yoksa (ya da kopmuşsa) açar. Kilit içinden çağrılır.
    private async Task<IChannel> GetChannelAsync(CancellationToken cancellationToken)
    {
        if (_channel is { IsOpen: true })
        {
            return _channel;
        }

        if (_connection is not { IsOpen: true })
        {
            // Ayarlar yapılandırmadan (Docker'da ortam değişkenlerinden) gelir.
            var factory = new ConnectionFactory
            {
                HostName = configuration["RabbitMq:Host"] ?? "rabbitmq",
                VirtualHost = configuration["RabbitMq:VirtualHost"] ?? "ygzbank",
                UserName = configuration["RabbitMq:User"]
                    ?? throw new InvalidOperationException("RabbitMq:User yapılandırılmamış."),
                Password = configuration["RabbitMq:Password"]
                    ?? throw new InvalidOperationException("RabbitMq:Password yapılandırılmamış."),
                // Bağlantı yönetim arayüzünde bu adla görünür.
                ClientProvidedName = "onboarding-publisher",
                // Bağlantı kurulamazsa bir isteği sonsuza dek bekletme.
                RequestedConnectionTimeout = TimeSpan.FromSeconds(3),
            };
            _connection = await factory.CreateConnectionAsync(cancellationToken);
        }

        // Publisher confirm açık kanal. TrackingEnabled: BasicPublishAsync her
        // mesaj için onayı kendisi bekler.
        _channel = await _connection.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true),
            cancellationToken);

        return _channel;
    }

    // Uygulama kapanırken kanalı ve bağlantıyı düzgünce kapat.
    public async ValueTask DisposeAsync()
    {
        if (_channel is not null) await _channel.DisposeAsync();
        if (_connection is not null) await _connection.DisposeAsync();
        _lock.Dispose();
    }
}
