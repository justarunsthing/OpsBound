using Confluent.Kafka;
using OpsBound.Contracts.Events;
using OpsBound.Contracts.Kafka;
using OpsBound.Persistence;

namespace OpsBound.Projector;

public sealed class ProjectorWorker(
    ILogger<ProjectorWorker> logger,
    KafkaOptions kafka,
    ProjectorOptions projector,
    InventoryApplyService inventory,
    ProjectorEvents events,
    IServiceScopeFactory scopes) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using (var scope = scopes.CreateAsyncScope())
        {
            await PersistenceServiceCollectionExtensions.MigrateAsync(scope.ServiceProvider, stoppingToken);
        }

        using var consumer = events.CreateConsumer(kafka.GroupId);
        consumer.Subscribe([KafkaTopics.RetailPos, KafkaTopics.RetailInventory]);

        logger.LogInformation(
            "OpsBound.Projector consuming {Pos} and {Inventory} as group {GroupId}. Low stock threshold is {Threshold}.",
            KafkaTopics.RetailPos,
            KafkaTopics.RetailInventory,
            kafka.GroupId,
            projector.LowStockThreshold);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var result = consumer.Consume(stoppingToken);

                await HandleAsync(consumer, result, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            consumer.Close();
        }
    }

    private async Task HandleAsync(
        IConsumer<string, string> consumer,
        ConsumeResult<string, string> result,
        CancellationToken stoppingToken)
    {
        await DeliveryProcessor.ProcessAsync(
            apply: async cancellationToken =>
            {
                var notice = await inventory.ApplyAsync(result.Topic, result.Message.Value ?? "", cancellationToken);
                if (notice is not null)
                {
                    await events.PublishLowStockAsync(notice, cancellationToken);
                    logger.LogInformation(
                        "Published low stock {ExceptionId} for {Sku} on hand {OnHandQty}.",
                        notice.ExceptionId,
                        notice.Sku,
                        notice.OnHandQty);
                }
            },
            deadLetter: (exception, attempts, cancellationToken) => events.PublishDeadLetterAsync(
                result.Topic,
                result.Message.Key ?? "",
                result.Message.Value ?? "",
                exception.Message,
                attempts,
                cancellationToken),
            maxAttempts: projector.MaxAttempts,
            delayForAttempt: attempt => TimeSpan.FromMilliseconds(200 * attempt),
            logger: logger,
            topic: result.Topic,
            key: result.Message.Key ?? "",
            cancellationToken: stoppingToken);

        consumer.Commit(result);
    }
}

