using System.Text.Json;
using Confluent.Kafka;
using OpsBound.Contracts.Events;
using OpsBound.Contracts.Kafka;
using OpsBound.Contracts.Time;

namespace OpsBound.Projector;

public sealed class ProjectorEvents(KafkaOptions options, TimeProvider time) : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IProducer<string, string> _producer = new ProducerBuilder<string, string>(ToProducerConfig(options)).Build();

    public Task PublishRawAsync(string topic, string key, string json, CancellationToken cancellationToken)
    {
        return _producer.ProduceAsync(
            topic,
            new Message<string, string> { Key = key, Value = json },
            cancellationToken);
    }

    public IConsumer<string, string> CreateConsumer(string groupId)
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = options.BootstrapServers,
            SecurityProtocol = Enum.Parse<SecurityProtocol>(options.SecurityProtocol),
            GroupId = groupId,
            ClientId = "opsbound-projector",
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
        };

        if (!string.IsNullOrWhiteSpace(options.SaslMechanism))
        {
            config.SaslMechanism = Enum.Parse<SaslMechanism>(options.SaslMechanism);
        }

        if (!string.IsNullOrWhiteSpace(options.SaslUsername))
        {
            config.SaslUsername = options.SaslUsername;
        }

        if (!string.IsNullOrWhiteSpace(options.SaslPassword))
        {
            config.SaslPassword = options.SaslPassword;
        }

        return new ConsumerBuilder<string, string>(config).Build();
    }

    public Task PublishLowStockAsync(LowStockNotice notice, CancellationToken cancellationToken)
    {
        var envelope = new EventEnvelope<LowStockDetectedData>
        {
            Id = notice.ExceptionId.ToString(),
            Type = EventTypes.LowStockDetected,
            Source = "opsbound://projector",
            Time = BritishTime.Now(time),
            Data = new LowStockDetectedData
            {
                ExceptionId = notice.ExceptionId.ToString(),
                StoreId = notice.StoreId,
                Sku = notice.Sku,
                OnHandQty = notice.OnHandQty,
                Threshold = notice.Threshold,
            },
        };

        return PublishAsync(KafkaTopics.OpsExceptions, notice.ExceptionId.ToString(), envelope, cancellationToken);
    }

    public Task PublishDeadLetterAsync(
        string originalTopic,
        string originalKey,
        string payload,
        string reason,
        int attempts,
        CancellationToken cancellationToken)
    {
        var envelope = new EventEnvelope<DeadLetterData>
        {
            Id = Guid.NewGuid().ToString("n"),
            Type = EventTypes.DeadLetter,
            Source = "opsbound://projector",
            Time = BritishTime.Now(time),
            Data = new DeadLetterData
            {
                OriginalTopic = originalTopic,
                OriginalKey = originalKey,
                Reason = reason,
                Attempts = attempts,
                Payload = payload,
            },
        };

        return PublishAsync(KafkaTopics.OpsDlq, originalKey, envelope, cancellationToken);
    }

    public void Dispose()
    {
        _producer.Flush(TimeSpan.FromSeconds(10));
        _producer.Dispose();
    }

    private Task PublishAsync<TData>(
        string topic,
        string key,
        EventEnvelope<TData> envelope,
        CancellationToken cancellationToken)
    {
        return _producer.ProduceAsync(
            topic,
            new Message<string, string>
            {
                Key = key,
                Value = JsonSerializer.Serialize(envelope, JsonOptions),
            },
            cancellationToken);
    }

    private static ProducerConfig ToProducerConfig(KafkaOptions kafka)
    {
        var config = new ProducerConfig
        {
            BootstrapServers = kafka.BootstrapServers,
            SecurityProtocol = Enum.Parse<SecurityProtocol>(kafka.SecurityProtocol),
            ClientId = "opsbound-projector",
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
