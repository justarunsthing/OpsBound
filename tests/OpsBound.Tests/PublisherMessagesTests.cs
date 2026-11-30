extern alias Publisher;

using System.Text.Json;
using OpsBound.Contracts.Events;
using Publisher::OpsBound.Publisher;

namespace OpsBound.Tests;

public class PublisherMessagesTests
{
    private static readonly DateTimeOffset When = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Seed_writes_receipts_and_one_sale()
    {
        var events = PublisherMessages.Create(new PublisherCommand.Seed(), When, () => "unused");

        Assert.Equal(
            [KafkaTopics.RetailInventory, KafkaTopics.RetailInventory, KafkaTopics.RetailPos],
            events.Select(outbound => outbound.Topic).ToArray());
        Assert.Equal(["SKU-100", "SKU-200", "STORE-01:SKU-100"], events.Select(outbound => outbound.Key).ToArray());
        Assert.Equal(
            ["evt-inv-seed-sku-100", "evt-inv-seed-sku-200", "evt-pos-seed-so-1001"],
            events.Select(outbound => outbound.EventId).ToArray());
        Assert.Equal(EventTypes.InventoryAdjusted, events[0].EventType);
        Assert.Equal(EventTypes.PosSale, events[2].EventType);
        Assert.Equal("SKU-100", Data(events[2]).GetProperty("sku").GetString());
        Assert.Equal(2, Data(events[2]).GetProperty("qty").GetInt32());
        Assert.Equal("sale", Data(events[2]).GetProperty("lineType").GetString());
    }

    [Fact]
    public void Burst_repeats_a_sale_on_the_store_sku_key()
    {
        var sequence = 0;
        var events = PublisherMessages.Create(
            new PublisherCommand.BurstPos("SKU-100", 2, 3, "STORE-01"),
            When,
            () => $"id-{++sequence}");

        Assert.Equal(3, events.Count);
        Assert.All(events, outbound =>
        {
            Assert.Equal(KafkaTopics.RetailPos, outbound.Topic);
            Assert.Equal("STORE-01:SKU-100", outbound.Key);
            Assert.Equal(EventTypes.PosSale, outbound.EventType);
            Assert.Equal(2, Data(outbound).GetProperty("qty").GetInt32());
        });
        Assert.Equal(["id-1", "id-2", "id-3"], events.Select(outbound => outbound.EventId).ToArray());
        Assert.Equal("SO-burst-3", Data(events[2]).GetProperty("orderId").GetString());
    }

    [Fact]
    public void Adjust_stock_uses_the_sku_as_the_key()
    {
        var events = PublisherMessages.Create(
            new PublisherCommand.AdjustStock("SKU-200", -4, "STORE-09", "receipt"),
            When,
            () => "id-adjust");

        var outbound = Assert.Single(events);
        Assert.Equal(KafkaTopics.RetailInventory, outbound.Topic);
        Assert.Equal("SKU-200", outbound.Key);
        Assert.Equal(EventTypes.InventoryAdjusted, outbound.EventType);
        Assert.Equal(-4, Data(outbound).GetProperty("qtyDelta").GetInt32());
        Assert.Equal("STORE-09", Data(outbound).GetProperty("storeId").GetString());
        Assert.Equal("receipt", Data(outbound).GetProperty("reason").GetString());
    }

    [Fact]
    public void Parse_reads_burst_and_adjust_flags()
    {
        var burst = PublisherCommands.Parse(["burst-pos", "--sku", "SKU-100", "--qty", "2"]);
        var ready = Assert.IsType<PublisherRequest.Ready>(burst);
        Assert.Equal(new PublisherCommand.BurstPos("SKU-100", 2, 1, "STORE-01"), ready.Command);

        var adjust = PublisherCommands.Parse(["adjust-stock", "--sku=SKU-200", "--qty", "-3", "--reason", "adjust"]);
        var adjustReady = Assert.IsType<PublisherRequest.Ready>(adjust);
        Assert.Equal(new PublisherCommand.AdjustStock("SKU-200", -3, "STORE-01", "adjust"), adjustReady.Command);
    }

    [Fact]
    public void Parse_rejects_a_burst_without_a_sku()
    {
        var request = PublisherCommands.Parse(["burst-pos", "--qty", "2"]);

        var invalid = Assert.IsType<PublisherRequest.Invalid>(request);
        Assert.Contains("--sku", invalid.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_with_no_args_stays_idle()
    {
        Assert.IsType<PublisherRequest.Idle>(PublisherCommands.Parse([]));
    }

    private static JsonElement Data(OutboundEvent outbound)
    {
        using var document = JsonDocument.Parse(outbound.Json);
        Assert.Equal(outbound.EventId, document.RootElement.GetProperty("id").GetString());
        Assert.Equal("opsbound://publisher", document.RootElement.GetProperty("source").GetString());

        return document.RootElement.GetProperty("data").Clone();
    }
}
