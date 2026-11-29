namespace OpsBound.Agent;

public sealed record ToolResult(string Name, string OutputJson);

public interface IInvoiceSource
{
    Task<IReadOnlyList<OverdueInvoice>> GetOverdueInvoicesAsync(CancellationToken cancellationToken);

    Task<CustomerRecord?> GetCustomerAsync(string customerId, CancellationToken cancellationToken);

    Task<OrderRecord?> GetOrderAsync(string orderNumber, CancellationToken cancellationToken);

    Task<int?> GetOnHandAsync(string storeId, string sku, CancellationToken cancellationToken);
}

public interface IStockSource
{
    Task<int?> GetProjectedQtyAsync(string storeId, string sku, CancellationToken cancellationToken);
}

public interface IPolicySource
{
    Task<IReadOnlyList<PolicyHit>> SearchAsync(string question, CancellationToken cancellationToken);
}

public sealed record OverdueInvoice(
    string Id,
    string CustomerId,
    string Number,
    decimal Amount,
    DateOnly DueDate,
    string Status);

public sealed record CustomerRecord(string Id, string DisplayName, bool CreditHold);

public sealed record OrderRecord(string Number, string CustomerId, string Status);

public sealed record PolicyHit(Guid ChunkId, string FileName, int Ordinal, string Snippet);
