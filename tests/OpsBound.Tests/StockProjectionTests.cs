extern alias Projector;

using OpsBound.Contracts.Events;
using Projector::OpsBound.Projector;

namespace OpsBound.Tests;

public class StockProjectionTests
{
    private const int Threshold = 10;

    [Fact]
    public void Duplicate_event_does_not_change_stock_again()
    {
        var ledger = new StockLedger();
        var receipt = new StockMovement("evt-inv-seed-sku-100", "STORE-01", "SKU-100", 24);
        var sale = new StockMovement("evt-pos-1", "STORE-01", "SKU-100", -20);

        Assert.Equal(24, ledger.Apply(receipt, Threshold).Qty);
        var firstSale = ledger.Apply(sale, Threshold);
        var secondSale = ledger.Apply(sale, Threshold);

        Assert.True(firstSale.Applied);
        Assert.Equal(4, firstSale.Qty);
        Assert.True(firstSale.RaisedLowStock);
        Assert.False(secondSale.Applied);
        Assert.False(secondSale.RaisedLowStock);
        Assert.Equal(4, ledger.Quantity("STORE-01", "SKU-100"));
    }

    [Fact]
    public void Low_stock_is_raised_only_when_quantity_crosses_below_the_threshold()
    {
        var ledger = new StockLedger();

        var receipt = ledger.Apply(new StockMovement("receipt", "STORE-01", "SKU-100", 24), Threshold);
        var smallSale = ledger.Apply(new StockMovement("small", "STORE-01", "SKU-100", -2), Threshold);
        var drop = ledger.Apply(new StockMovement("drop", "STORE-01", "SKU-100", -15), Threshold);

        Assert.False(receipt.RaisedLowStock);
        Assert.Equal(22, smallSale.Qty);
        Assert.False(smallSale.RaisedLowStock);
        Assert.Equal(7, drop.Qty);
        Assert.True(drop.RaisedLowStock);
    }

    [Fact]
    public void Sale_decrements_and_return_increments()
    {
        var sale = StockMovements.Parse(
            """
            {"id":"evt-pos-1","type":"retail.pos.sale","source":"opsbound://publisher","time":"2026-01-15T12:00:00Z","data":{"storeId":"STORE-01","sku":"SKU-100","qty":2,"orderId":"SO-1001","lineType":"sale"}}
            """);
        var returned = StockMovements.Parse(
            """
            {"id":"evt-pos-2","type":"retail.pos.sale","source":"opsbound://publisher","time":"2026-01-15T12:00:00Z","data":{"storeId":"STORE-01","sku":"SKU-100","qty":2,"orderId":"SO-1002","lineType":"return"}}
            """);
        var receipt = StockMovements.Parse(
            """
            {"id":"evt-inv-1","type":"retail.inventory.adjusted","source":"opsbound://publisher","time":"2026-01-15T12:00:00Z","data":{"storeId":"STORE-01","sku":"SKU-200","qtyDelta":80,"reason":"receipt"}}
            """);

        Assert.Equal(-2, sale.Delta);
        Assert.Equal(2, returned.Delta);
        Assert.Equal(80, receipt.Delta);
        Assert.Equal(EventTypes.PosSale, "retail.pos.sale");
    }

    [Fact]
    public void Unsupported_event_type_is_rejected()
    {
        var exception = Assert.Throws<ProjectionException>(() => StockMovements.Parse(
            """
            {"id":"evt-1","type":"ops.agent.command","source":"opsbound://publisher","time":"2026-01-15T12:00:00Z","data":{"storeId":"STORE-01","sku":"SKU-100"}}
            """));

        Assert.Contains("Unsupported event type", exception.Message, StringComparison.Ordinal);
    }
}
