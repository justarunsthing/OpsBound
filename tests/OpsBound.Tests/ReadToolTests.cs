using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpsBound.Agent;
using OpsBound.MockBc;
using OpsBound.Persistence;
using OpsBound.Rag;

namespace OpsBound.Tests;

public class ReadToolTests : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _client;

    public ReadToolTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Overdue_invoices_customer_and_order_come_from_mock_bc()
    {
        var tools = Tools(_client, new NoProjection(), new UnusedPolicies());

        var invoices = await tools.InvokeAsync("GetOverdueInvoices", new Dictionary<string, string?>(), CancellationToken.None);
        var customer = await tools.InvokeAsync(
            "GetCustomer",
            new Dictionary<string, string?> { ["customerId"] = "CUST-1003" },
            CancellationToken.None);
        var missing = await tools.InvokeAsync(
            "GetCustomer",
            new Dictionary<string, string?> { ["customerId"] = "CUST-9999" },
            CancellationToken.None);
        var order = await tools.InvokeAsync(
            "GetOrderStatus",
            new Dictionary<string, string?> { ["orderNumber"] = "SO-1001" },
            CancellationToken.None);

        using var invoiceDocument = JsonDocument.Parse(invoices.OutputJson);

        var numbers = invoiceDocument.RootElement.EnumerateArray().Select(item => item.GetProperty("number").GetString()).ToArray();

        Assert.Contains("INV-2001", numbers);
        Assert.DoesNotContain("INV-2004", numbers);
        Assert.DoesNotContain("INV-2003", numbers);

        using var customerDocument = JsonDocument.Parse(customer.OutputJson);
        Assert.True(customerDocument.RootElement.GetProperty("creditHold").GetBoolean());
        Assert.Contains("\"found\":false", missing.OutputJson, StringComparison.Ordinal);
        Assert.Contains("CUST-1001", order.OutputJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stock_uses_the_mock_shop_when_no_projection_exists()
    {
        var tools = Tools(_client, new NoProjection(), new UnusedPolicies());

        var result = await tools.InvokeAsync(
            "GetStockLevel",
            new Dictionary<string, string?> { ["storeId"] = "STORE-01", ["sku"] = "SKU-100" },
            CancellationToken.None);

        using var document = JsonDocument.Parse(result.OutputJson);
        Assert.Equal(24, document.RootElement.GetProperty("qty").GetInt32());
        Assert.Equal("mock", document.RootElement.GetProperty("source").GetString());
    }

    [Fact]
    public async Task Draft_tool_does_not_read_data()
    {
        var tools = Tools(_client, new NoProjection(), new UnusedPolicies());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => tools.InvokeAsync(
            "ProposeReorder",
            new Dictionary<string, string?>(),
            CancellationToken.None));

        Assert.Contains("ProposeReorder", exception.Message, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task Projection_wins_and_search_cites_the_credit_hold_policy()
    {
        await using var provider = BuildStore();
        await PersistenceServiceCollectionExtensions.MigrateAsync(provider, CancellationToken.None);
        await using var scope = provider.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<OpsBoundDbContext>();
        var index = scope.ServiceProvider.GetRequiredService<PolicyIndex>();

        await index.IngestDirectoryAsync(PolicyIndex.FindPoliciesDirectory(AppContext.BaseDirectory), CancellationToken.None);

        db.ProjectedStock.Add(new ProjectedStock
        {
            StoreId = "STORE-READ",
            Sku = "SKU-READ",
            Qty = 4,
            UpdatedAt = DateTimeOffset.UtcNow,
            LastEventId = "evt-read-tool",
        });

        await db.SaveChangesAsync();

        try
        {
            var tools = new ReadToolExecutor(new MockBcClient(_client), new ProjectedStockSource(db), new PolicySearchSource(index));
            var stock = await tools.InvokeAsync(
                "GetStockLevel",
                new Dictionary<string, string?> { ["storeId"] = "STORE-READ", ["sku"] = "SKU-READ" },
                CancellationToken.None);
            var policies = await tools.InvokeAsync(
                "SearchPolicies",
                new Dictionary<string, string?> { ["question"] = "Which customer is on credit hold?" },
                CancellationToken.None);

            using var stockDocument = JsonDocument.Parse(stock.OutputJson);

            Assert.Equal(4, stockDocument.RootElement.GetProperty("qty").GetInt32());
            Assert.Equal("projected", stockDocument.RootElement.GetProperty("source").GetString());

            using var policyDocument = JsonDocument.Parse(policies.OutputJson);
            Assert.Equal("credit-hold.md", policyDocument.RootElement[0].GetProperty("fileName").GetString());
        }
        finally
        {
            var row = await db.ProjectedStock.FindAsync(["STORE-READ", "SKU-READ"]);

            if (row is not null)
            {
                db.ProjectedStock.Remove(row);
                await db.SaveChangesAsync();
            }
        }
    }

    private static ReadToolExecutor Tools(HttpClient client, IStockSource stock, IPolicySource policies)
    {
        return new ReadToolExecutor(new MockBcClient(client), stock, policies);
    }

    private static ServiceProvider BuildStore()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:OpsBound"] = "Host=localhost;Port=5433;Database=opsbound;Username=opsbound;Password=opsbound",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddOpsBoundPersistence(configuration);
        services.AddOpsBoundRag(configuration);

        return services.BuildServiceProvider();
    }

    private sealed class NoProjection : IStockSource
    {
        public Task<int?> GetProjectedQtyAsync(string storeId, string sku, CancellationToken cancellationToken)
        {
            return Task.FromResult<int?>(null);
        }
    }

    private sealed class UnusedPolicies : IPolicySource
    {
        public Task<IReadOnlyList<PolicyHit>> SearchAsync(string question, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("Search was not expected.");
        }
    }
}
