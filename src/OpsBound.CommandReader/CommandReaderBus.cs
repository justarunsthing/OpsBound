using System.Text.Json;
using Confluent.Kafka;
using OpsBound.Contracts.Events;
using OpsBound.Contracts.Kafka;
using OpsBound.Contracts.Time;

namespace OpsBound.CommandReader;

public sealed class CommandReaderBus(KafkaOptions options, TimeProvider time) : IDisposable
{
    public const string Source = "opsbound://command-reader";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IProducer<string, string> _producer = new ProducerBuilder<string, string>(ToProducerConfig(options)).Build();

    public IConsumer<string, string> CreateConsumer(string groupId)
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = options.BootstrapServers,
            SecurityProtocol = Enum.Parse<SecurityProtocol>(options.SecurityProtocol),
            GroupId = groupId,
            ClientId = "opsbound-command-reader",
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
        };

        ApplySasl(config, options);

        return new ConsumerBuilder<string, string>(config).Build();
    }

    public Task PublishDeadLetterAsync(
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
            Source = Source,
            Time = BritishTime.Now(time),
            Data = new DeadLetterData
            {
                OriginalTopic = KafkaTopics.OpsAgentCommands,
                OriginalKey = originalKey,
                Reason = reason,
                Attempts = attempts,
                Payload = payload,
            },
        };

        return _producer.ProduceAsync(
            KafkaTopics.OpsDlq,
            new Message<string, string>
            {
                Key = originalKey,
                Value = JsonSerializer.Serialize(envelope, Json),
            },
            cancellationToken);
    }

    public void Dispose()
    {
        _producer.Flush(TimeSpan.FromSeconds(10));
        _producer.Dispose();
    }

    private static ProducerConfig ToProducerConfig(KafkaOptions kafka)
    {
        var config = new ProducerConfig
        {
            BootstrapServers = kafka.BootstrapServers,
            SecurityProtocol = Enum.Parse<SecurityProtocol>(kafka.SecurityProtocol),
            ClientId = "opsbound-command-reader",
            Acks = Acks.All,
        };

        ApplySasl(config, kafka);

        return config;
    }

    private static void ApplySasl(ClientConfig config, KafkaOptions kafka)
    {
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
    }
}
