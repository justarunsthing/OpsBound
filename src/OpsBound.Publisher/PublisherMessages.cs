using System.Text.Json;
using OpsBound.Contracts.Events;

namespace OpsBound.Publisher;

public sealed record OutboundEvent(string Topic, string Key, string EventId, string EventType, string Json);

public static class PublisherMessages
{
    public const string Source = "opsbound://publisher";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<OutboundEvent> Create(
        PublisherCommand command,
        DateTimeOffset time,
        Func<string> nextId)
    {
        return command switch
        {
            PublisherCommand.Seed => Seed(time),
            PublisherCommand.BurstPos burst => Burst(burst, time, nextId),
            PublisherCommand.AdjustStock adjust => [Adjust(adjust, time, nextId())],
            _ => throw new ArgumentOutOfRangeException(nameof(command)),
        };
    }

    public static string PosKey(string storeId, string sku) => $"{storeId}:{sku}";

    private static IReadOnlyList<OutboundEvent> Seed(DateTimeOffset time)
    {
        return
        [
            Inventory(
                "evt-inv-seed-sku-100",
                time,
                new InventoryAdjustmentData
                {
                    StoreId = PublisherCommands.DefaultStoreId,
                    Sku = "SKU-100",
                    QtyDelta = 24,
                    Reason = "receipt",
                }),
            Inventory(
                "evt-inv-seed-sku-200",
                time,
                new InventoryAdjustmentData
                {
                    StoreId = PublisherCommands.DefaultStoreId,
                    Sku = "SKU-200",
                    QtyDelta = 80,
                    Reason = "receipt",
                }),
            Pos(
                "evt-pos-seed-so-1001",
                time,
                new PosSaleData
                {
                    StoreId = PublisherCommands.DefaultStoreId,
                    Sku = "SKU-100",
                    Qty = 2,
                    OrderId = "SO-1001",
                    LineType = "sale",
                }),
        ];
    }

    private static IReadOnlyList<OutboundEvent> Burst(
        PublisherCommand.BurstPos burst,
        DateTimeOffset time,
        Func<string> nextId)
    {
        var events = new OutboundEvent[burst.Count];

        for (var index = 0; index < burst.Count; index++)
        {
            events[index] = Pos(
                nextId(),
                time,
                new PosSaleData
                {
                    StoreId = burst.StoreId,
                    Sku = burst.Sku,
                    Qty = burst.Qty,
                    OrderId = $"SO-burst-{index + 1}",
                    LineType = "sale",
                });
        }

        return events;
    }

    private static OutboundEvent Adjust(
        PublisherCommand.AdjustStock adjust,
        DateTimeOffset time,
        string eventId)
    {
        return Inventory(
            eventId,
            time,
            new InventoryAdjustmentData
            {
                StoreId = adjust.StoreId,
                Sku = adjust.Sku,
                QtyDelta = adjust.QtyDelta,
                Reason = adjust.Reason,
            });
    }

    private static OutboundEvent Pos(string eventId, DateTimeOffset time, PosSaleData data)
    {
        return Serialize(
            KafkaTopics.RetailPos,
            PosKey(data.StoreId, data.Sku),
            new EventEnvelope<PosSaleData>
            {
                Id = eventId,
                Type = EventTypes.PosSale,
                Source = Source,
                Time = time,
                Data = data,
            });
    }

    private static OutboundEvent Inventory(string eventId, DateTimeOffset time, InventoryAdjustmentData data)
    {
        return Serialize(
            KafkaTopics.RetailInventory,
            data.Sku,
            new EventEnvelope<InventoryAdjustmentData>
            {
                Id = eventId,
                Type = EventTypes.InventoryAdjusted,
                Source = Source,
                Time = time,
                Data = data,
            });
    }

    private static OutboundEvent Serialize<TData>(
        string topic,
        string key,
        EventEnvelope<TData> envelope)
    {
        return new OutboundEvent(
            topic,
            key,
            envelope.Id,
            envelope.Type,
            JsonSerializer.Serialize(envelope, JsonOptions));
    }
}
