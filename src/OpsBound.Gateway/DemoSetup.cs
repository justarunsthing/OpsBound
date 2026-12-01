using Microsoft.EntityFrameworkCore;
using OpsBound.Persistence;
using OpsBound.Rag;

namespace OpsBound.Gateway;

public sealed record DemoSetupResult(int Policies, bool StockReady);

public sealed class DemoSetup(
    DemoReset reset,
    PolicyIndex index,
    DemoBurstPublisher burst,
    OpsBoundDbContext db)
{
    public async Task<DemoSetupResult> PrepareAsync(string contentRoot, CancellationToken cancellationToken)
    {
        await reset.ClearAsync(cancellationToken);
        var directory = Directory.Exists("/policies")
            ? "/policies"
            : PolicyIndex.FindPoliciesDirectory(contentRoot);
        var files = await index.IngestDirectoryAsync(directory, cancellationToken);
        await burst.PublishSeedAsync(cancellationToken);
        var ready = await WaitForSeedStockAsync(cancellationToken);

        return new DemoSetupResult(files, ready);
    }

    private async Task<bool> WaitForSeedStockAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var rows = await db.ProjectedStock
                .AsNoTracking()
                .Where(stock => stock.StoreId == DemoBurstPublisher.StoreId
                    && (stock.Sku == "SKU-100" || stock.Sku == "SKU-200"))
                .Select(stock => new { stock.Sku, stock.Qty })
                .ToListAsync(cancellationToken);

            var sku100 = rows.FirstOrDefault(row => row.Sku == "SKU-100")?.Qty;
            var sku200 = rows.FirstOrDefault(row => row.Sku == "SKU-200")?.Qty;

            if (sku100 == 22 && sku200 == 80)
            {
                return true;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
        }

        return false;
    }
}
