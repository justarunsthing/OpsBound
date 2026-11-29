using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpsBound.Agent;
using OpsBound.Persistence;

namespace OpsBound.Tests;

public class DraftToolTests
{
    [PostgresFact]
    public async Task Draft_stays_pending_and_publishes_nothing()
    {
        var publisher = new RecordingPublisher();

        await using var provider = Build();
        await PersistenceServiceCollectionExtensions.MigrateAsync(provider, CancellationToken.None);
        await using var scope = provider.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<OpsBoundDbContext>();
        var drafts = new DraftToolExecutor(db, TimeProvider.System, publisher);
        var created = new List<Guid>();

        try
        {
            created.Add(await DraftAsync(drafts, "DraftCollectionsEmail", new Dictionary<string, string?>
            {
                ["customerId"] = "CUST-1001",
                ["invoiceNumber"] = "INV-2001",
            }));
            created.Add(await DraftAsync(drafts, "ProposeReorder", new Dictionary<string, string?>
            {
                ["storeId"] = "STORE-01",
                ["sku"] = "SKU-100",
                ["qty"] = "6",
            }));
            created.Add(await DraftAsync(drafts, "ProposeStockAdjustment", new Dictionary<string, string?>
            {
                ["storeId"] = "STORE-01",
                ["sku"] = "SKU-100",
                ["qtyDelta"] = "-2",
            }));

            var rows = await db.Approvals.Where(approval => created.Contains(approval.Id)).ToListAsync();

            Assert.Equal(3, rows.Count);
            Assert.All(rows, approval =>
            {
                Assert.Equal(DraftToolExecutor.Pending, approval.Status);
                Assert.Null(approval.DecidedAt);
                Assert.Null(approval.DecidedBy);
            });
            Assert.Contains("INV-2001", rows.Single(approval => approval.Type == "DraftCollectionsEmail").PayloadJson, StringComparison.Ordinal);
            Assert.Contains("6", rows.Single(approval => approval.Type == "ProposeReorder").PayloadJson, StringComparison.Ordinal);
            Assert.Contains("-2", rows.Single(approval => approval.Type == "ProposeStockAdjustment").PayloadJson, StringComparison.Ordinal);
            Assert.Equal(0, publisher.Calls);

            await Assert.ThrowsAsync<InvalidOperationException>(() => drafts.InvokeAsync(
                "GetCustomer",
                new Dictionary<string, string?> { ["customerId"] = "CUST-1001" },
                CancellationToken.None));
            Assert.Equal(0, publisher.Calls);
        }
        finally
        {
            var rows = await db.Approvals.Where(approval => created.Contains(approval.Id)).ToListAsync();

            db.Approvals.RemoveRange(rows);

            await db.SaveChangesAsync();
        }
    }

    private static async Task<Guid> DraftAsync(
        DraftToolExecutor drafts,
        string name,
        Dictionary<string, string?> arguments)
    {
        var result = await drafts.InvokeAsync(name, arguments, CancellationToken.None);

        using var document = JsonDocument.Parse(result.OutputJson);

        Assert.Equal(DraftToolExecutor.Pending, document.RootElement.GetProperty("status").GetString());

        return document.RootElement.GetProperty("approvalId").GetGuid();
    }

    private static ServiceProvider Build()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:OpsBound"] = "Host=localhost;Port=5433;Database=opsbound;Username=opsbound;Password=opsbound",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddOpsBoundPersistence(configuration);

        return services.BuildServiceProvider();
    }

    private sealed class RecordingPublisher : IAgentCommandPublisher
    {
        public int Calls { get; private set; }

        public Task PublishAsync(Guid approvalId, string commandName, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }
}
