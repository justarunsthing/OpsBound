using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace OpsBound.Agent;

public sealed class MockBcClient(HttpClient http) : IInvoiceSource
{
    public const string CompanyId = "opsbound";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<OverdueInvoice>> GetOverdueInvoicesAsync(CancellationToken cancellationToken)
    {
        var invoices = await http.GetFromJsonAsync<List<OverdueInvoice>>(
            $"/api/v2.0/companies/{CompanyId}/salesInvoices?status=Open&overdue=true",
            Json,
            cancellationToken);

        return invoices ?? [];
    }

    public Task<CustomerRecord?> GetCustomerAsync(string customerId, CancellationToken cancellationToken)
    {
        return ReadOrNull<CustomerRecord>(
            $"/api/v2.0/companies/{CompanyId}/customers/{Uri.EscapeDataString(customerId)}",
            cancellationToken);
    }

    public Task<OrderRecord?> GetOrderAsync(string orderNumber, CancellationToken cancellationToken)
    {
        return ReadOrNull<OrderRecord>(
            $"/api/v2.0/companies/{CompanyId}/salesOrders/{Uri.EscapeDataString(orderNumber)}",
            cancellationToken);
    }

    public async Task<int?> GetOnHandAsync(string storeId, string sku, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(
            $"/api/v2.0/companies/{CompanyId}/items/{Uri.EscapeDataString(sku)}/inventory",
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        var rows = await response.Content.ReadFromJsonAsync<List<InventoryRow>>(Json, cancellationToken);

        return rows?.FirstOrDefault(row => row.StoreId == storeId)?.OnHand;
    }

    private async Task<T?> ReadOrNull<T>(string path, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(path, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return default;
        }

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken);
    }

    private sealed record InventoryRow(string StoreId, int OnHand);
}
