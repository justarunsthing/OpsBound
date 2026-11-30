extern alias Projector;

using Microsoft.Extensions.Logging;
using Projector::OpsBound.Projector;

namespace OpsBound.Tests;

public class ProjectionRuleTests
{
    [Fact]
    public void Same_envelope_twice_moves_stock_once()
    {
        const string json =
            """
            {"id":"evt-pos-once","type":"retail.pos.sale","source":"opsbound://publisher","time":"2026-01-15T12:00:00Z","data":{"storeId":"STORE-01","sku":"SKU-100","qty":20,"orderId":"SO-1","lineType":"sale"}}
            """;

        var ledger = new StockLedger();
        ledger.Apply(new StockMovement("receipt", "STORE-01", "SKU-100", 24), threshold: 10);
        var first = ledger.Apply(StockMovements.Parse(json), threshold: 10);
        var second = ledger.Apply(StockMovements.Parse(json), threshold: 10);

        Assert.True(first.Applied);
        Assert.Equal(4, first.Qty);
        Assert.True(first.RaisedLowStock);
        Assert.False(second.Applied);
        Assert.Equal(4, ledger.Quantity("STORE-01", "SKU-100"));
    }

    [Fact]
    public async Task Poison_message_is_dead_lettered_once_after_five_attempts()
    {
        var applies = 0;
        Exception? recorded = null;
        var recordedAttempts = 0;

        await DeliveryProcessor.ProcessAsync(
            apply: _ =>
            {
                applies++;
                throw new ProjectionException("Event envelope is not valid JSON.");
            },
            deadLetter: (exception, attempts, _) =>
            {
                recorded = exception;
                recordedAttempts = attempts;
                return Task.CompletedTask;
            },
            maxAttempts: 5,
            delayForAttempt: _ => TimeSpan.Zero,
            logger: new QuietLogger(),
            topic: "retail.pos.v1",
            key: "STORE-01:SKU-100",
            CancellationToken.None);

        Assert.Equal(5, applies);
        Assert.Equal(5, recordedAttempts);
        Assert.IsType<ProjectionException>(recorded);
    }

    [Fact]
    public async Task Successful_delivery_does_not_dead_letter()
    {
        var applies = 0;
        var deadLetters = 0;

        await DeliveryProcessor.ProcessAsync(
            apply: _ =>
            {
                applies++;
                return Task.CompletedTask;
            },
            deadLetter: (_, _, _) =>
            {
                deadLetters++;
                return Task.CompletedTask;
            },
            maxAttempts: 5,
            delayForAttempt: _ => TimeSpan.Zero,
            logger: new QuietLogger(),
            topic: "retail.inventory.v1",
            key: "SKU-100",
            CancellationToken.None);

        Assert.Equal(1, applies);
        Assert.Equal(0, deadLetters);
    }

    private sealed class QuietLogger : ILogger
    {
        public IDisposable BeginScope<TState>(TState state) where TState : notnull => Empty.Instance;

        public bool IsEnabled(LogLevel logLevel) => false;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
        }

        private sealed class Empty : IDisposable
        {
            public static readonly Empty Instance = new();

            public void Dispose()
            {
            }
        }
    }
}
