using System.Text.Json;
using Confluent.Kafka;
using OpsBound.Agent;
using OpsBound.Contracts;
using OpsBound.Contracts.Events;
using OpsBound.Contracts.Kafka;
using OpsBound.Contracts.Time;

namespace OpsBound.Gateway;

public sealed class KafkaAgentCommandPublisher : IAgentCommandPublisher, IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IConfiguration _configuration;
    private readonly TimeProvider _time;
    private readonly ILogger<KafkaAgentCommandPublisher> _logger;
    private readonly object _gate = new();
    private IProducer<string, string>? _producer;

    public KafkaAgentCommandPublisher(
        IConfiguration configuration,
        TimeProvider time,
        ILogger<KafkaAgentCommandPublisher> logger)
    {
        _configuration = configuration;
        _time = time;
        _logger = logger;
    }

    public async Task PublishAsync(PublishedCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var envelope = new EventEnvelope<AgentCommandData>
        {
            Id = command.CommandId,
            Type = EventTypes.AgentCommand,
            Source = "opsbound://gateway",
            Time = BritishTime.Now(_time),
            Data = new AgentCommandData
            {
                CommandId = command.CommandId,
                ApprovalId = command.ApprovalId.ToString(),
                CommandName = command.CommandName,
                Sku = command.Sku,
                Qty = command.Qty,
            },
        };

        var result = await Producer().ProduceAsync(
            KafkaTopics.OpsAgentCommands,
            new Message<string, string>
            {
                Key = command.CommandId,
                Value = JsonSerializer.Serialize(envelope, Json),
            },
            cancellationToken);

        using (OpsLog.Begin(_logger, eventId: command.CommandId, approvalId: command.ApprovalId))
        {
            _logger.LogInformation(
                "Published {CommandId} for approval {ApprovalId} to {Topic} partition {Partition} offset {Offset}",
                command.CommandId,
                command.ApprovalId,
                result.Topic,
                result.Partition.Value,
                result.Offset.Value);
        }
    }

    public void Dispose()
    {
        if (_producer is null)
        {
            return;
        }

        _producer.Flush(TimeSpan.FromSeconds(10));
        _producer.Dispose();
        _producer = null;
    }

    private IProducer<string, string> Producer()
    {
        if (_producer is not null)
        {
            return _producer;
        }

        lock (_gate)
        {
            if (_producer is not null)
            {
                return _producer;
            }

            var options = KafkaOptions.Bind(_configuration);
            _producer = new ProducerBuilder<string, string>(ToProducerConfig(options)).Build();

            return _producer;
        }
    }

    private static ProducerConfig ToProducerConfig(KafkaOptions kafka)
    {
        var config = new ProducerConfig
        {
            BootstrapServers = kafka.BootstrapServers,
            SecurityProtocol = Enum.Parse<SecurityProtocol>(kafka.SecurityProtocol),
            ClientId = "opsbound-gateway",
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
