using Confluent.Kafka;
using OpsBound.Contracts.Kafka;
using OpsBound.Contracts.Time;

namespace OpsBound.Publisher;

public sealed class KafkaEventPublisher(
    KafkaOptions options,
    ILogger<KafkaEventPublisher> logger,
    TimeProvider time) : IAsyncDisposable
{
    private readonly IProducer<string, string> _producer = new ProducerBuilder<string, string>(ToProducerConfig(options)).Build();

    private int _disposed;

    public async Task PublishAsync(PublisherCommand command, CancellationToken cancellationToken = default)
    {
        var events = PublisherMessages.Create(command, BritishTime.Now(time), () => Guid.NewGuid().ToString("n"));

        foreach (var outbound in events)
        {
            var result = await _producer.ProduceAsync(
                outbound.Topic,
                new Message<string, string> { Key = outbound.Key, Value = outbound.Json },
                cancellationToken);

            logger.LogInformation(
                "Published {EventId} {EventType} to {Topic} key {Key} partition {Partition} offset {Offset}",
                outbound.EventId,
                outbound.EventType,
                result.Topic,
                outbound.Key,
                result.Partition.Value,
                result.Offset.Value);
        }
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return ValueTask.CompletedTask;
        }

        _producer.Flush(TimeSpan.FromSeconds(10));
        _producer.Dispose();

        return ValueTask.CompletedTask;
    }

    private static ProducerConfig ToProducerConfig(KafkaOptions kafka)
    {
        var config = new ProducerConfig
        {
            BootstrapServers = kafka.BootstrapServers,
            SecurityProtocol = Enum.Parse<SecurityProtocol>(kafka.SecurityProtocol),
            ClientId = "opsbound-publisher",
            Acks = Acks.All,
        };

        if (!string.IsNullOrWhiteSpace(kafka.SaslMechanism))
        {
            config.SaslMechanism = Enum.Parse<SaslMechanism>(kafka.SaslMechanism);
        }

        if (!string.IsNullOrWhiteSpace(kafka.SaslUsername))
        {
            config.SaslUsername = kafka.SaslUsername;
        }

        if (!string.IsNullOrWhiteSpace(kafka.SaslPassword))
        {
            config.SaslPassword = kafka.SaslPassword;
        }

        return config;
    }
}
