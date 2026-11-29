using Microsoft.EntityFrameworkCore;
using OpsBound.Persistence;

namespace OpsBound.Agent;

public sealed class ProjectedStockSource(OpsBoundDbContext db) : IStockSource
{
    public async Task<int?> GetProjectedQtyAsync(string storeId, string sku, CancellationToken cancellationToken)
    {
        var row = await db.ProjectedStock
            .AsNoTracking()
            .SingleOrDefaultAsync(stock => stock.StoreId == storeId && stock.Sku == sku, cancellationToken);

        return row?.Qty;
    }
}
