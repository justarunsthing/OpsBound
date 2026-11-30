using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpsBound.Contracts;
using OpsBound.Contracts.Events;
using OpsBound.Contracts.Time;
using OpsBound.Persistence;

namespace OpsBound.Projector;

public sealed record LowStockNotice(Guid ExceptionId, string StoreId, string Sku, int OnHandQty, int Threshold);

public sealed class InventoryApplyService(
    IServiceScopeFactory scopes,
    ProjectorOptions options,
    TimeProvider time,
    ILogger<InventoryApplyService> logger)
{
    public async Task<LowStockNotice?> ApplyAsync(string topic, string json, CancellationToken cancellationToken)
    {
        var movement = StockMovements.Parse(json);
        await using var scope = scopes.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<OpsBoundDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var now = BritishTime.Now(time);

        db.ProcessedEvents.Add(new ProcessedEvent
        {
            EventId = movement.EventId,
            Topic = topic,
            ProcessedAt = now,
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            db.ChangeTracker.Clear();
            await transaction.RollbackAsync(cancellationToken);
            logger.LogInformation("Skipped duplicate event {EventId}.", movement.EventId);

            return null;
        }

        var stock = await db.ProjectedStock.FindAsync([movement.StoreId, movement.Sku], cancellationToken);
        var before = stock?.Qty ?? 0;
        var after = StockRules.NextQty(before, movement.Delta);

        if (stock is null)
        {
            stock = new ProjectedStock
            {
                StoreId = movement.StoreId,
                Sku = movement.Sku,
            };
            db.ProjectedStock.Add(stock);
        }

        stock.Qty = after;
        stock.UpdatedAt = now;
        stock.LastEventId = movement.EventId;

        LowStockNotice? notice = null;

        if (StockRules.CrossedBelowThreshold(before, after, options.LowStockThreshold))
        {
            var exceptionId = StockRules.LowStockExceptionId(movement.EventId);

            db.Exceptions.Add(new OpsException
            {
                Id = exceptionId,
                Type = EventTypes.LowStockDetected,
                Sku = movement.Sku,
                Status = "Open",
                SourceEventId = movement.EventId,
                CreatedAt = now,
            });

            notice = new LowStockNotice(
                exceptionId,
                movement.StoreId,
                movement.Sku,
                after,
                options.LowStockThreshold);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        using (OpsLog.Begin(logger, eventId: movement.EventId))
        {
            logger.LogInformation(
                "Projected {StoreId} {Sku} from {Before} to {After} for {EventId}.",
                movement.StoreId,
                movement.Sku,
                before,
                after,
                movement.EventId);
        }

        return notice;
    }

    private static bool IsUniqueViolation(DbUpdateException exception)
    {
        return exception.InnerException is PostgresException postgres
            && postgres.SqlState == PostgresErrorCodes.UniqueViolation;
    }
}
