using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpsBound.Persistence;
using OpsBound.Rag;

namespace OpsBound.Tests;

public class PolicySearchTests
{
    private const string ConnectionString =
        "Host=localhost;Port=5433;Database=opsbound;Username=opsbound;Password=opsbound";

    [PostgresFact]
    public async Task Ingest_is_repeatable_and_search_cites_the_matching_policy()
    {
        var policies = PolicyIndex.FindPoliciesDirectory(AppContext.BaseDirectory);
        await using var provider = Build();
        await PersistenceServiceCollectionExtensions.MigrateAsync(provider, CancellationToken.None);

        await using var scope = provider.CreateAsyncScope();
        var index = scope.ServiceProvider.GetRequiredService<PolicyIndex>();
        var db = scope.ServiceProvider.GetRequiredService<OpsBoundDbContext>();

        await index.IngestDirectoryAsync(policies, CancellationToken.None);
        await index.IngestDirectoryAsync(policies, CancellationToken.None);

        Assert.Equal(1, await db.Documents.CountAsync(document => document.FileName == "credit-hold.md"));
        Assert.Equal(4, await db.Chunks.CountAsync(chunk => chunk.Document.FileName == "credit-hold.md"));

        var credit = await index.SearchAsync("Which customer is on credit hold?", 3, CancellationToken.None);
        var refund = await index.SearchAsync("How much is a beanie refund?", 3, CancellationToken.None);

        Assert.Equal("credit-hold.md", credit[0].FileName);
        Assert.Contains("Ledger Street", credit[0].Snippet, StringComparison.Ordinal);
        Assert.Equal("returns.md", refund[0].FileName);
        Assert.Contains("18.00", refund[0].Snippet, StringComparison.Ordinal);
    }

    private static ServiceProvider Build()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:OpsBound"] = ConnectionString,
            })
            .Build();

        var services = new ServiceCollection();
        services.AddOpsBoundPersistence(configuration);
        services.AddOpsBoundRag(configuration);

        return services.BuildServiceProvider();
    }
}

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        try
        {
            using var client = new TcpClient();
            var connected = client.ConnectAsync("127.0.0.1", 5433).Wait(TimeSpan.FromMilliseconds(400));

            if (!connected || !client.Connected)
            {
                Skip = "Compose Postgres on localhost:5433 is not running.";
            }
        }
        catch (Exception)
        {
            Skip = "Compose Postgres on localhost:5433 is not running.";
        }
    }
}
