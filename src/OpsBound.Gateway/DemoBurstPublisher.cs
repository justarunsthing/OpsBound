using System.Text.Json;
using Confluent.Kafka;
using OpsBound.Contracts.Events;
using OpsBound.Contracts.Kafka;
using OpsBound.Contracts.Time;

namespace OpsBound.Gateway;

public sealed class DemoBurstPublisher : IDisposable
{
    public const string StoreId = "STORE-01";

    public const string Sku = "SKU-100";

    public const int SaleQty = 20;

    public const int Count = 2;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IConfiguration _configuration;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private IProducer<string, string>? _producer;

    public DemoBurstPublisher(IConfiguration configuration, TimeProvider time)
    {
        _configuration = configuration;
        _time = time;
    }

    public async Task<int> PublishAsync(CancellationToken cancellationToken)
    {
        var time = BritishTime.Now(_time);
        var producer = Producer();

        for (var index = 0; index < Count; index++)
        {
            var eventId = Guid.NewGuid().ToString("n");
            var envelope = new EventEnvelope<PosSaleData>
            {
                Id = eventId,
                Type = EventTypes.PosSale,
                Source = "opsbound://gateway",
                Time = time,
                Data = new PosSaleData
                {
                    StoreId = StoreId,
                    Sku = Sku,
                    Qty = SaleQty,
                    OrderId = $"SO-burst-{index + 1}",
                    LineType = "sale",
                },
            };

            await producer.ProduceAsync(
                KafkaTopics.RetailPos,
                new Message<string, string>
                {
                    Key = $"{StoreId}:{Sku}",
                    Value = JsonSerializer.Serialize(envelope, Json),
                },
                cancellationToken);
        }

        return Count;
    }

    public async Task PublishSeedAsync(CancellationToken cancellationToken)
    {
        var time = BritishTime.Now(_time);
        var producer = Producer();

        await ProduceAsync(
            producer,
            KafkaTopics.RetailInventory,
            "SKU-100",
            new EventEnvelope<InventoryAdjustmentData>
            {
                Id = "evt-inv-seed-sku-100",
                Type = EventTypes.InventoryAdjusted,
                Source = "opsbound://gateway",
                Time = time,
                Data = new InventoryAdjustmentData
                {
                    StoreId = StoreId,
                    Sku = "SKU-100",
                    QtyDelta = 24,
                    Reason = "receipt",
                },
            },
            cancellationToken);

        await ProduceAsync(
            producer,
            KafkaTopics.RetailInventory,
            "SKU-200",
            new EventEnvelope<InventoryAdjustmentData>
            {
                Id = "evt-inv-seed-sku-200",
                Type = EventTypes.InventoryAdjusted,
                Source = "opsbound://gateway",
                Time = time,
                Data = new InventoryAdjustmentData
                {
                    StoreId = StoreId,
                    Sku = "SKU-200",
                    QtyDelta = 80,
                    Reason = "receipt",
                },
            },
            cancellationToken);

        await ProduceAsync(
            producer,
            KafkaTopics.RetailPos,
            $"{StoreId}:{Sku}",
            new EventEnvelope<PosSaleData>
            {
                Id = "evt-pos-seed-so-1001",
                Type = EventTypes.PosSale,
                Source = "opsbound://gateway",
                Time = time,
                Data = new PosSaleData
                {
                    StoreId = StoreId,
                    Sku = Sku,
                    Qty = 2,
                    OrderId = "SO-1001",
                    LineType = "sale",
                },
            },
            cancellationToken);
    }

    private static Task ProduceAsync<TData>(
        IProducer<string, string> producer,
        string topic,
        string key,
        EventEnvelope<TData> envelope,
        CancellationToken cancellationToken)
    {
        return producer.ProduceAsync(
            topic,
            new Message<string, string>
            {
                Key = key,
                Value = JsonSerializer.Serialize(envelope, Json),
            },
            cancellationToken);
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
            var config = new ProducerConfig
            {
                BootstrapServers = options.BootstrapServers,
                SecurityProtocol = Enum.Parse<SecurityProtocol>(options.SecurityProtocol),
                ClientId = "opsbound-gateway-burst",
                Acks = Acks.All,
                MessageTimeoutMs = 8_000,
                SocketTimeoutMs = 8_000,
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

            _producer = new ProducerBuilder<string, string>(config).Build();

            return _producer;
        }
    }
}
