extern alias Projector;

using System.Net.Sockets;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpsBound.Contracts.Events;
using OpsBound.Contracts.Kafka;
using OpsBound.Persistence;
using Projector::OpsBound.Projector;

namespace OpsBound.Tests;

public class ComposeProjectionTests
{
    private const string ConnectionString =
        "Host=localhost;Port=5433;Database=opsbound;Username=opsbound;Password=opsbound";

    [ComposeFact]
    public async Task Same_published_event_changes_stock_once()
    {
        var suffix = Guid.NewGuid().ToString("n")[..8];
        var eventId = "evt-proof-" + suffix;
        var sku = "SKU-PROOF-" + suffix;
        var json = JsonSerializer.Serialize(
            new
            {
                id = eventId,
                type = EventTypes.InventoryAdjusted,
                source = "opsbound://proof",
                time = "2026-01-15T12:00:00Z",
                data = new
                {
                    storeId = "STORE-PROOF",
                    sku,
                    qtyDelta = 7,
                    reason = "receipt",
                },
            },
            JsonSerializerOptions.Web);

        await using var provider = Build();
        await PersistenceServiceCollectionExtensions.MigrateAsync(provider, CancellationToken.None);

        var events = provider.GetRequiredService<ProjectorEvents>();
        await events.PublishRawAsync(KafkaTopics.RetailInventory, sku, json, CancellationToken.None);
        await events.PublishRawAsync(KafkaTopics.RetailInventory, sku, json, CancellationToken.None);

        var apply = provider.GetRequiredService<InventoryApplyService>();
        await apply.ApplyAsync(KafkaTopics.RetailInventory, json, CancellationToken.None);
        await apply.ApplyAsync(KafkaTopics.RetailInventory, json, CancellationToken.None);

        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpsBoundDbContext>();
        var stock = await db.ProjectedStock.FindAsync(["STORE-PROOF", sku]);
        var processed = await db.ProcessedEvents.CountAsync(row => row.EventId == eventId);

        Assert.NotNull(stock);
        Assert.Equal(7, stock.Qty);
        Assert.Equal(1, processed);
    }

    [ComposeFact]
    public async Task Poison_payload_is_readable_on_the_dead_letter_topic()
    {
        var suffix = Guid.NewGuid().ToString("n")[..8];
        var key = "proof-" + suffix;
        const string payload = "not-json";

        await using var provider = Build();
        var events = provider.GetRequiredService<ProjectorEvents>();

        await DeliveryProcessor.ProcessAsync(
            apply: _ => throw new ProjectionException("Event envelope is not valid JSON."),
            deadLetter: (exception, attempts, cancellationToken) => events.PublishDeadLetterAsync(
                KafkaTopics.RetailPos,
                key,
                payload,
                exception.Message,
                attempts,
                cancellationToken),
            maxAttempts: 5,
            delayForAttempt: _ => TimeSpan.Zero,
            logger: provider.GetRequiredService<ILogger<ComposeProjectionTests>>(),
            topic: KafkaTopics.RetailPos,
            key: key,
            CancellationToken.None);

        using var consumer = events.CreateConsumer("opsbound-proof-" + suffix);
        consumer.Subscribe(KafkaTopics.OpsDlq);
        var deadline = DateTime.UtcNow.AddSeconds(20);
        string? json = null;

        while (DateTime.UtcNow < deadline && json is null)
        {
            var result = consumer.Consume(TimeSpan.FromSeconds(2));

            if (result?.Message.Key == key)
            {
                json = result.Message.Value;
            }
        }

        consumer.Close();

        Assert.NotNull(json);

        using var document = JsonDocument.Parse(json);
        Assert.Equal(EventTypes.DeadLetter, document.RootElement.GetProperty("type").GetString());
        Assert.Equal(KafkaTopics.RetailPos, document.RootElement.GetProperty("data").GetProperty("originalTopic").GetString());
        Assert.Equal(key, document.RootElement.GetProperty("data").GetProperty("originalKey").GetString());
        Assert.Equal(5, document.RootElement.GetProperty("data").GetProperty("attempts").GetInt32());
        Assert.Equal(payload, document.RootElement.GetProperty("data").GetProperty("payload").GetString());
    }

    private static ServiceProvider Build()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:OpsBound"] = ConnectionString,
                ["Kafka:BootstrapServers"] = KafkaOptions.LocalBootstrapServers,
                ["Kafka:SecurityProtocol"] = KafkaOptions.PlaintextProtocol,
                ["Kafka:GroupId"] = KafkaOptions.DefaultGroupId,
                ["Projector:LowStockThreshold"] = "10",
                ["Projector:MaxAttempts"] = "5",
            })
            .Build();

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(KafkaOptions.Bind(configuration));
        services.AddSingleton(ProjectorOptions.Bind(configuration));
        services.AddOpsBoundPersistence(configuration);
        services.AddSingleton<InventoryApplyService>();
        services.AddSingleton<ProjectorEvents>();

        return services.BuildServiceProvider();
    }
}

public sealed class ComposeFactAttribute : FactAttribute
{
    public ComposeFactAttribute()
    {
        if (!PortOpen(5433) || !PortOpen(19092))
        {
            Skip = "Compose Postgres on localhost:5433 and Redpanda on localhost:19092 are not running.";
        }
    }

    private static bool PortOpen(int port)
    {
        try
        {
            using var client = new TcpClient();
            var connected = client.ConnectAsync("127.0.0.1", port).Wait(TimeSpan.FromMilliseconds(400));
            return connected && client.Connected;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
