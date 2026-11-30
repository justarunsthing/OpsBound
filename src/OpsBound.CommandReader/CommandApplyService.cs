using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpsBound.Contracts;
using OpsBound.Contracts.Events;
using OpsBound.Contracts.Time;
using OpsBound.Persistence;

namespace OpsBound.CommandReader;

public sealed class CommandApplyService(
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<CommandApplyService> logger)
{
    public const string AppliedKind = "command.applied";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task ApplyAsync(string json, CancellationToken cancellationToken)
    {
        var envelope = JsonSerializer.Deserialize<EventEnvelope<AgentCommandData>>(json, Json)
            ?? throw new InvalidOperationException("Command JSON is empty.");

        if (!string.Equals(envelope.Type, EventTypes.AgentCommand, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Command type '{envelope.Type}' is not {EventTypes.AgentCommand}.");
        }

        var data = envelope.Data ?? throw new InvalidOperationException("Command data is missing.");
        var commandId = Require(data.CommandId, "commandId");
        var commandName = Require(data.CommandName, "commandName");
        var sku = data.Sku ?? "";

        if (commandId.Length > 128 || commandName.Length > 128 || sku.Length > 64)
        {
            throw new InvalidOperationException("Command fields are longer than the stored columns.");
        }

        Guid? approvalId = Guid.TryParse(data.ApprovalId, out var parsed) ? parsed : null;
        var now = BritishTime.Now(time);

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OpsBoundDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        db.AppliedCommands.Add(new AppliedCommand
        {
            CommandId = commandId,
            ApprovalId = data.ApprovalId ?? "",
            CommandName = commandName,
            Sku = sku,
            Qty = data.Qty,
            AppliedAt = now,
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            db.ChangeTracker.Clear();
            await transaction.RollbackAsync(cancellationToken);
            logger.LogInformation("Skipped duplicate command {CommandId}.", commandId);
            return;
        }

        db.AuditEvents.Add(new AuditEvent
        {
            Id = Guid.NewGuid(),
            ApprovalId = approvalId,
            Kind = AppliedKind,
            DetailJson = JsonSerializer.Serialize(new
            {
                commandId,
                commandName,
                sku,
                qty = data.Qty,
            }, Json),
            CreatedAt = now,
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        using (OpsLog.Begin(logger, eventId: commandId, approvalId: approvalId))
        {
            logger.LogInformation(
                "Recorded {CommandName} {CommandId} for approval {ApprovalId}.",
                commandName,
                commandId,
                data.ApprovalId);
        }
    }

    private static string Require(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Command {name} is required.");
        }

        return value.Trim();
    }

    private static bool IsUniqueViolation(DbUpdateException exception)
    {
        return exception.InnerException is PostgresException postgres
            && postgres.SqlState == PostgresErrorCodes.UniqueViolation;
    }
}
