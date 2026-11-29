using System.Text.Json;

namespace OpsBound.Agent;

public sealed class ReadToolExecutor(IInvoiceSource invoices, IStockSource stock, IPolicySource policies)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ToolResult> InvokeAsync(
        string name,
        IReadOnlyDictionary<string, string?> arguments,
        CancellationToken cancellationToken)
    {
        var tool = AgentTools.Allow(name);

        if (tool.Kind != ToolKind.Read)
        {
            throw new InvalidOperationException($"Tool '{name}' does not read data.");
        }

        object output = name switch
        {
            "GetOverdueInvoices" => await invoices.GetOverdueInvoicesAsync(cancellationToken),
            "GetCustomer" => await CustomerAsync(arguments, cancellationToken),
            "GetStockLevel" => await StockAsync(arguments, cancellationToken),
            "GetOrderStatus" => await OrderAsync(arguments, cancellationToken),
            "SearchPolicies" => await policies.SearchAsync(Required(arguments, "question"), cancellationToken),
            _ => throw new ToolNotAllowedException(name),
        };

        return new ToolResult(name, JsonSerializer.Serialize(output, Json));
    }

    private async Task<object> CustomerAsync(
        IReadOnlyDictionary<string, string?> arguments,
        CancellationToken cancellationToken)
    {
        var customer = await invoices.GetCustomerAsync(Required(arguments, "customerId"), cancellationToken);

        return customer is null ? new { found = false } : customer;
    }

    private async Task<object> OrderAsync(
        IReadOnlyDictionary<string, string?> arguments,
        CancellationToken cancellationToken)
    {
        var order = await invoices.GetOrderAsync(Required(arguments, "orderNumber"), cancellationToken);

        return order is null ? new { found = false } : order;
    }

    private async Task<object> StockAsync(
        IReadOnlyDictionary<string, string?> arguments,
        CancellationToken cancellationToken)
    {
        var storeId = Required(arguments, "storeId");
        var sku = Required(arguments, "sku");
        var projected = await stock.GetProjectedQtyAsync(storeId, sku, cancellationToken);

        if (projected is not null)
        {
            return new { storeId, sku, qty = projected.Value, source = "projected" };
        }

        var onHand = await invoices.GetOnHandAsync(storeId, sku, cancellationToken);

        return onHand is null
            ? new { storeId, sku, found = false, source = "none" }
            : new { storeId, sku, qty = onHand.Value, source = "mock" };
    }

    private static string Required(IReadOnlyDictionary<string, string?> arguments, string key)
    {
        if (arguments.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        throw new ArgumentException($"'{key}' is required.", key);
    }
}
