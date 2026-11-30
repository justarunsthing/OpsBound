extern alias CommandReader;

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using CommandReader::OpsBound.CommandReader;
using OpsBound.Persistence;

namespace OpsBound.Tests;

public class CommandApplyTests
{
    private const string ConnectionString =
        "Host=localhost;Port=5433;Database=opsbound;Username=opsbound;Password=opsbound";

    [PostgresFact]
    public async Task A_command_is_recorded_once_and_a_repeat_is_skipped()
    {
        var commandId = "cmd-test-" + Guid.NewGuid().ToString("n");
        var approvalId = Guid.NewGuid();
        var json = JsonSerializer.Serialize(new
        {
            id = commandId,
            type = "ops.agent.command",
            source = "opsbound://gateway",
            time = "2026-11-30T21:00:00+00:00",
            data = new
            {
                commandId,
                approvalId = approvalId.ToString(),
                commandName = "ProposeReorder",
                sku = "SKU-100",
                qty = 28,
            },
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        await using var provider = Build();
        await PersistenceServiceCollectionExtensions.MigrateAsync(provider, CancellationToken.None);
        var apply = provider.GetRequiredService<CommandApplyService>();

        try
        {
            await apply.ApplyAsync(json, CancellationToken.None);
            await apply.ApplyAsync(json, CancellationToken.None);

            await using var scope = provider.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<OpsBoundDbContext>();
            var saved = await db.AppliedCommands.SingleAsync(item => item.CommandId == commandId);
            var audits = await db.AuditEvents.Where(item => item.ApprovalId == approvalId).ToListAsync();

            Assert.Equal("ProposeReorder", saved.CommandName);
            Assert.Equal("SKU-100", saved.Sku);
            Assert.Equal(28, saved.Qty);
            Assert.Equal(approvalId.ToString(), saved.ApprovalId);
            Assert.Single(audits);
            Assert.Equal(CommandApplyService.AppliedKind, audits[0].Kind);
            Assert.Contains(commandId, audits[0].DetailJson, StringComparison.Ordinal);
        }
        finally
        {
            await using var scope = provider.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<OpsBoundDbContext>();
            var saved = await db.AppliedCommands.SingleOrDefaultAsync(item => item.CommandId == commandId);
            if (saved is not null)
            {
                db.AppliedCommands.Remove(saved);
            }

            var audits = await db.AuditEvents.Where(item => item.ApprovalId == approvalId).ToListAsync();
            db.AuditEvents.RemoveRange(audits);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Bad_command_json_is_refused()
    {
        await using var provider = Build();
        var apply = provider.GetRequiredService<CommandApplyService>();

        await Assert.ThrowsAsync<JsonException>(() => apply.ApplyAsync("not-json", CancellationToken.None));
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
        services.AddLogging(logging => logging.AddDebug());
        services.AddSingleton(TimeProvider.System);
        services.AddOpsBoundPersistence(configuration);
        services.AddSingleton<CommandApplyService>();

        return services.BuildServiceProvider();
    }
}
