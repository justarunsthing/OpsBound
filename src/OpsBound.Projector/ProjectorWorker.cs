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

        using var consumer = events.CreateConsumer();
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
        var attempts = 0;

        while (true)
        {
            try
            {
                var notice = await inventory.ApplyAsync(result.Topic, result.Message.Value ?? "", stoppingToken);

                if (notice is not null)
                {
                    await events.PublishLowStockAsync(notice, stoppingToken);
                    logger.LogInformation(
                        "Published low stock {ExceptionId} for {Sku} on hand {OnHandQty}.",
                        notice.ExceptionId,
                        notice.Sku,
                        notice.OnHandQty);
                }

                consumer.Commit(result);

                return;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                attempts++;
                logger.LogWarning(
                    exception,
                    "Attempt {Attempt} of {MaxAttempts} failed for {Topic} key {Key}.",
                    attempts,
                    projector.MaxAttempts,
                    result.Topic,
                    result.Message.Key);

                if (attempts >= projector.MaxAttempts)
                {
                    await events.PublishDeadLetterAsync(
                        result.Topic,
                        result.Message.Key ?? "",
                        result.Message.Value ?? "",
                        exception.Message,
                        attempts,
                        stoppingToken);
                    consumer.Commit(result);

                    logger.LogError(
                        "Dead-lettered {Topic} key {Key} after {Attempts} attempts.",
                        result.Topic,
                        result.Message.Key,
                        attempts);

                    return;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(200 * attempts), stoppingToken);
            }
        }
    }
}
