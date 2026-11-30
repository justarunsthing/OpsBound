using Microsoft.EntityFrameworkCore;
using OpsBound.Persistence;

namespace OpsBound.Gateway;

public sealed record ExceptionView(
    Guid Id,
    string Type,
    string? Sku,
    string? CustomerId,
    string Status,
    string? SourceEventId,
    DateTimeOffset CreatedAt);

public sealed record AuditView(
    Guid Id,
    Guid? ConversationId,
    Guid? ApprovalId,
    string Kind,
    string DetailJson,
    DateTimeOffset CreatedAt);

public sealed class OpsLists(OpsBoundDbContext db)
{
    public const string Open = "Open";

    public const int DefaultTake = 50;

    public async Task<IReadOnlyList<ExceptionView>> ListOpenExceptionsAsync(int? take, CancellationToken cancellationToken)
    {
        var limit = Limit(take);

        return await db.Exceptions
            .AsNoTracking()
            .Where(item => item.Status == Open)
            .OrderByDescending(item => item.CreatedAt)
            .Take(limit)
            .Select(item => new ExceptionView(
                item.Id,
                item.Type,
                item.Sku,
                item.CustomerId,
                item.Status,
                item.SourceEventId,
                item.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AuditView>> ListAuditAsync(int? take, CancellationToken cancellationToken)
    {
        var limit = Limit(take);

        return await db.AuditEvents
            .AsNoTracking()
            .OrderBy(item => item.CreatedAt)
            .Take(limit)
            .Select(item => new AuditView(
                item.Id,
                item.ConversationId,
                item.ApprovalId,
                item.Kind,
                item.DetailJson,
                item.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    private static int Limit(int? take)
    {
        if (take is null or < 1)
        {
            return DefaultTake;
        }

        return Math.Min(take.Value, 200);
    }
}
