using System.Security.Cryptography;
using System.Text;

namespace OpsBound.Projector;

public sealed record StockMovement(string EventId, string StoreId, string Sku, int Delta);

public readonly record struct LedgerApplication(bool Applied, int Qty, bool RaisedLowStock);

public static class StockRules
{
    public static int NextQty(int current, int delta) => checked(current + delta);

    public static bool CrossedBelowThreshold(int before, int after, int threshold) =>
        before >= threshold && after < threshold;

    public static Guid LowStockExceptionId(string eventId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("opsbound.low-stock:" + eventId));

        return new Guid(hash.AsSpan(0, 16));
    }
}

/// <summary>
/// In-memory stock rules used by the database apply path. A repeated event id does not change quantity.
/// </summary>
public sealed class StockLedger
{
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly Dictionary<(string StoreId, string Sku), int> _quantities = new();

    public int Quantity(string storeId, string sku) =>
        _quantities.TryGetValue((storeId, sku), out var qty) ? qty : 0;

    public LedgerApplication Apply(StockMovement movement, int threshold)
    {
        if (!_seen.Add(movement.EventId))
        {
            return new LedgerApplication(false, Quantity(movement.StoreId, movement.Sku), false);
        }

        var before = Quantity(movement.StoreId, movement.Sku);
        var after = StockRules.NextQty(before, movement.Delta);

        _quantities[(movement.StoreId, movement.Sku)] = after;

        return new LedgerApplication(
            true,
            after,
            StockRules.CrossedBelowThreshold(before, after, threshold));
    }
}
