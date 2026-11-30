using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpsBound.Agent;
using OpsBound.Contracts.Time;
using OpsBound.Persistence;

namespace OpsBound.Tests;

public class ReorderProposalTests
{
    private const string ConnectionString =
        "Host=localhost;Port=5433;Database=opsbound;Username=opsbound;Password=opsbound";

    [PostgresFact]
    public async Task Reorder_waits_for_approval_and_publishes_nothing()
    {
        var publisher = new RecordingPublisher();
        await using var provider = Build(publisher);
        await PersistenceServiceCollectionExtensions.MigrateAsync(provider, CancellationToken.None);
        await using var scope = provider.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<OpsBoundDbContext>();
        var reorder = scope.ServiceProvider.GetRequiredService<ReorderProposal>();
        var existing = await db.ProjectedStock.SingleOrDefaultAsync(item =>
            item.StoreId == ReorderProposal.StoreId && item.Sku == ReorderProposal.Sku);
        var inserted = existing is null;
        var previousQty = existing?.Qty ?? 0;
        var previousEvent = existing?.LastEventId ?? "";
        var previousUpdated = existing?.UpdatedAt ?? default;

        if (existing is null)
        {
            existing = new ProjectedStock
            {
                StoreId = ReorderProposal.StoreId,
                Sku = ReorderProposal.Sku,
                LastEventId = "evt-reorder-test",
            };
            db.ProjectedStock.Add(existing);
        }

        existing.Qty = 4;
        existing.UpdatedAt = BritishTime.Now(TimeProvider.System);

        await db.SaveChangesAsync();

        Guid? approvalId = null;

        try
        {
            var above = existing;
            above.Qty = 22;

            await db.SaveChangesAsync();
            await Assert.ThrowsAsync<InvalidOperationException>(() => reorder.ProposeAsync(CancellationToken.None));

            above.Qty = 4;

            await db.SaveChangesAsync();

            var result = await reorder.ProposeAsync(CancellationToken.None);
            using var document = JsonDocument.Parse(result.OutputJson);
            approvalId = document.RootElement.GetProperty("approvalId").GetGuid();
            var saved = await db.Approvals.SingleAsync(item => item.Id == approvalId);

            Assert.Equal("ProposeReorder", saved.Type);
            Assert.Equal(DraftToolExecutor.Pending, saved.Status);
            Assert.Contains("\"qty\":6", saved.PayloadJson, StringComparison.Ordinal);
            Assert.Equal(0, publisher.Calls);

            await Assert.ThrowsAsync<InvalidOperationException>(() => reorder.ProposeAsync(CancellationToken.None));

            Assert.Equal(0, publisher.Calls);
        }
        finally
        {
            db.ChangeTracker.Clear();

            if (approvalId is Guid id)
            {
                var approval = await db.Approvals.SingleOrDefaultAsync(item => item.Id == id);

                if (approval is not null)
                {
                    db.Approvals.Remove(approval);
                }
            }

            var stock = await db.ProjectedStock.SingleAsync(item =>
                item.StoreId == ReorderProposal.StoreId && item.Sku == ReorderProposal.Sku);

            if (inserted)
            {
                db.ProjectedStock.Remove(stock);
            }
            else
            {
                stock.Qty = previousQty;
                stock.LastEventId = previousEvent;
                stock.UpdatedAt = previousUpdated;
            }

            await db.SaveChangesAsync();
        }
    }

    private static ServiceProvider Build(RecordingPublisher publisher)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:OpsBound"] = ConnectionString,
            })
            .Build();
        var services = new ServiceCollection();
        services.AddOpsBoundPersistence(configuration);
        services.AddOpsBoundAgent(configuration);
        services.AddSingleton<IAgentCommandPublisher>(publisher);

        return services.BuildServiceProvider();
    }

    private sealed class RecordingPublisher : IAgentCommandPublisher
    {
        public int Calls { get; private set; }

        public Task PublishAsync(PublishedCommand command, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }
}
