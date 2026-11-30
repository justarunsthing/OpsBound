using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OpsBound.Contracts;
using OpsBound.Contracts.Time;
using OpsBound.Persistence;

namespace OpsBound.Agent;

public sealed class ApprovalNotFoundException(Guid id)
    : Exception($"Approval '{id}' was not found.")
{
    public Guid Id { get; } = id;
}

public sealed class ApprovalAlreadyDecidedException(Guid id, string status)
    : Exception($"Approval '{id}' is already {status}.")
{
    public Guid Id { get; } = id;

    public string Status { get; } = status;
}

public sealed record ApprovalView(
    Guid Id,
    string Type,
    string Status,
    string PayloadJson,
    string? DecidedBy,
    DateTimeOffset? DecidedAt,
    DateTimeOffset CreatedAt);

public sealed class ApprovalDecider(
    OpsBoundDbContext db,
    TimeProvider time,
    IAgentCommandPublisher commands,
    ILogger<ApprovalDecider> logger)
{
    public const string Approved = "Approved";

    public const string Rejected = "Rejected";

    public const string ApprovedKind = "approval.approved";

    public const string RejectedKind = "approval.rejected";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<ApprovalView>> ListPendingAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Approvals
            .AsNoTracking()
            .Where(approval => approval.Status == DraftToolExecutor.Pending)
            .OrderBy(approval => approval.CreatedAt)
            .ToListAsync(cancellationToken);

        return rows.Select(ToView).ToArray();
    }

    public async Task<ApprovalView> DecideAsync(
        Guid id,
        string status,
        string decidedBy,
        CancellationToken cancellationToken)
    {
        var decision = status.Trim();
        var who = decidedBy.Trim();

        if (decision is not (Approved or Rejected))
        {
            throw new ArgumentException("Status must be Approved or Rejected.", nameof(status));
        }

        if (string.IsNullOrWhiteSpace(who) || who.Length > 200)
        {
            throw new ArgumentException("DecidedBy is required.", nameof(decidedBy));
        }

        var approval = await db.Approvals.SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw new ApprovalNotFoundException(id);

        if (approval.Status != DraftToolExecutor.Pending)
        {
            throw new ApprovalAlreadyDecidedException(id, approval.Status);
        }

        var now = BritishTime.Now(time);
        string? commandId = null;

        if (decision == Approved)
        {
            var command = ToCommand(approval);
            commandId = command.CommandId;
            await commands.PublishAsync(command, cancellationToken);
        }

        approval.Status = decision;
        approval.DecidedBy = who;
        approval.DecidedAt = now;

        db.AuditEvents.Add(new AuditEvent
        {
            Id = Guid.NewGuid(),
            ApprovalId = approval.Id,
            Kind = decision == Approved ? ApprovedKind : RejectedKind,
            DetailJson = JsonSerializer.Serialize(new
            {
                status = decision,
                decidedBy = who,
                commandId,
            }, Json),
            CreatedAt = now,
        });

        await db.SaveChangesAsync(cancellationToken);

        using (OpsLog.Begin(logger, eventId: commandId, approvalId: approval.Id))
        {
            logger.LogInformation("Approval {approvalId} is {Status}.", approval.Id, decision);
        }

        return ToView(approval);
    }

    private static PublishedCommand ToCommand(Approval approval)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(approval.PayloadJson) ? "{}" : approval.PayloadJson);
        var root = document.RootElement;
        var qty = ReadInt(root, "qty") ?? ReadInt(root, "qtyDelta") ?? 0;

        return new PublishedCommand(
            approval.Id,
            approval.Id.ToString("n"),
            approval.Type,
            ReadString(root, "sku"),
            qty);
    }

    private static ApprovalView ToView(Approval approval)
    {
        return new ApprovalView(
            approval.Id,
            approval.Type,
            approval.Status,
            approval.PayloadJson,
            approval.DecidedBy,
            approval.DecidedAt,
            approval.CreatedAt);
    }

    private static string ReadString(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
    }

    private static int? ReadInt(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : null;
    }
}
