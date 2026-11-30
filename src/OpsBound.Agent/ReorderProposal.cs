using Microsoft.EntityFrameworkCore;
using OpsBound.Persistence;

namespace OpsBound.Agent;

public sealed class ReorderProposal(OpsBoundDbContext db, DraftToolExecutor drafts)
{
    public const string StoreId = "STORE-01";

    public const string Sku = "SKU-100";

    public const int TargetQty = 10;

    public async Task<ToolResult> ProposeAsync(CancellationToken cancellationToken)
    {
        var waiting = await db.Approvals
            .AsNoTracking()
            .Where(approval => approval.Status == DraftToolExecutor.Pending && approval.Type == "ProposeReorder")
            .Select(approval => approval.PayloadJson)
            .ToListAsync(cancellationToken);

        if (waiting.Any(payload => payload.Contains($"\"sku\":\"{Sku}\"", StringComparison.Ordinal)
            && payload.Contains($"\"storeId\":\"{StoreId}\"", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"A reorder for {Sku} at {StoreId} is already waiting.");
        }

        var stock = await db.ProjectedStock
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.StoreId == StoreId && item.Sku == Sku, cancellationToken);

        if (stock is null || stock.Qty >= TargetQty)
        {
            throw new InvalidOperationException(
                $"{StoreId} {Sku} is not below {TargetQty}. Run the burst and leave the Projector running.");
        }

        var qty = TargetQty - stock.Qty;

        return await drafts.InvokeAsync("ProposeReorder", new Dictionary<string, string?>
        {
            ["storeId"] = StoreId,
            ["sku"] = Sku,
            ["qty"] = qty.ToString(),
        }, cancellationToken);
    }
}
