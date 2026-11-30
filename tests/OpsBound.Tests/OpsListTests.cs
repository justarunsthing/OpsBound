extern alias Gateway;

using System.Net.Http.Json;
using System.Text.Json;
using Gateway::OpsBound.Gateway;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpsBound.Contracts.Events;
using OpsBound.Contracts.Time;
using OpsBound.Persistence;

namespace OpsBound.Tests;

public class OpsListTests
{
    private const string ConnectionString =
        "Host=localhost;Port=5433;Database=opsbound;Username=opsbound;Password=opsbound";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [PostgresFact]
    public async Task Lists_open_exceptions_and_audit_in_time_order()
    {
        await using var factory = new WebApplicationFactory<GatewayMarker>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:OpsBound"] = ConnectionString,
                });
            });
        });

        await using var scope = factory.Services.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<OpsBoundDbContext>();
        var now = BritishTime.Now(TimeProvider.System);
        var open = new OpsException
        {
            Id = Guid.NewGuid(),
            Type = EventTypes.LowStockDetected,
            Sku = "SKU-LIST",
            Status = OpsLists.Open,
            SourceEventId = "evt-list-open",
            CreatedAt = now,
        };
        var closed = new OpsException
        {
            Id = Guid.NewGuid(),
            Type = EventTypes.LowStockDetected,
            Sku = "SKU-CLOSED",
            Status = "Closed",
            SourceEventId = "evt-list-closed",
            CreatedAt = now.AddMinutes(1),
        };
        var older = new AuditEvent
        {
            Id = Guid.NewGuid(),
            Kind = "policy.cited",
            DetailJson = """{"files":["collections.md"]}""",
            CreatedAt = now,
        };
        var newer = new AuditEvent
        {
            Id = Guid.NewGuid(),
            ApprovalId = Guid.NewGuid(),
            Kind = "approval.approved",
            DetailJson = """{"status":"Approved","decidedBy":"manager"}""",
            CreatedAt = now.AddMinutes(1),
        };

        db.Exceptions.AddRange(open, closed);
        db.AuditEvents.AddRange(newer, older);

        await db.SaveChangesAsync();

        try
        {
            var client = factory.CreateClient();
            var exceptions = await client.GetFromJsonAsync<List<ExceptionView>>("/exceptions", Json);
            var audit = await client.GetFromJsonAsync<List<AuditView>>("/audit?take=200", Json);

            Assert.NotNull(exceptions);
            Assert.Contains(exceptions, item => item.Id == open.Id && item.Sku == "SKU-LIST" && item.Status == OpsLists.Open);
            Assert.DoesNotContain(exceptions, item => item.Id == closed.Id);
            Assert.NotNull(audit);
            var cited = audit.FindIndex(item => item.Id == older.Id);
            var approved = audit.FindIndex(item => item.Id == newer.Id);
            Assert.True(cited >= 0 && approved > cited);
        }
        finally
        {
            db.ChangeTracker.Clear();

            var exceptions = await db.Exceptions.Where(item => item.Id == open.Id || item.Id == closed.Id).ToListAsync();
            var audits = await db.AuditEvents.Where(item => item.Id == older.Id || item.Id == newer.Id).ToListAsync();

            db.Exceptions.RemoveRange(exceptions);
            db.AuditEvents.RemoveRange(audits);

            await db.SaveChangesAsync();
        }
    }
}
