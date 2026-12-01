using Microsoft.EntityFrameworkCore;
using OpsBound.Persistence;

namespace OpsBound.Gateway;

public static class DemoResetGate
{
    public const string HeaderName = "X-Demo-Reset";

    public const string KeyName = "Demo:ResetKey";

    public static bool IsConfigured(string? expected) => !string.IsNullOrWhiteSpace(expected);

    public static bool Allows(string? expected, string? given) =>
        IsConfigured(expected) && string.Equals(expected, given, StringComparison.Ordinal);
}

public sealed record DemoTableCounts(
    int Conversations,
    int Messages,
    int ToolInvocations,
    int Approvals,
    int AuditEvents,
    int ProcessedEvents,
    int ProjectedStock,
    int Exceptions,
    int AppliedCommands,
    int Documents,
    int Chunks);

public sealed record DemoResetResult(DemoTableCounts Before, DemoTableCounts After);

public sealed class DemoReset(OpsBoundDbContext db)
{
    public async Task<DemoResetResult> ClearAsync(CancellationToken cancellationToken)
    {
        var before = await CountsAsync(cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            """
            TRUNCATE TABLE
              "Messages",
              "ToolInvocations",
              "Approvals",
              "AuditEvents",
              "ProcessedEvents",
              "ProjectedStock",
              "Exceptions",
              "AppliedCommands",
              "Chunks",
              "Documents",
              "Conversations"
            RESTART IDENTITY CASCADE
            """,
            cancellationToken);

        return new DemoResetResult(before, await CountsAsync(cancellationToken));
    }

    private async Task<DemoTableCounts> CountsAsync(CancellationToken cancellationToken)
    {
        return new DemoTableCounts(
            await db.Conversations.CountAsync(cancellationToken),
            await db.Messages.CountAsync(cancellationToken),
            await db.ToolInvocations.CountAsync(cancellationToken),
            await db.Approvals.CountAsync(cancellationToken),
            await db.AuditEvents.CountAsync(cancellationToken),
            await db.ProcessedEvents.CountAsync(cancellationToken),
            await db.ProjectedStock.CountAsync(cancellationToken),
            await db.Exceptions.CountAsync(cancellationToken),
            await db.AppliedCommands.CountAsync(cancellationToken),
            await db.Documents.CountAsync(cancellationToken),
            await db.Chunks.CountAsync(cancellationToken));
    }
}
