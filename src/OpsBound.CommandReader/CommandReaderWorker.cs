using Confluent.Kafka;
using OpsBound.Contracts.Events;

namespace OpsBound.CommandReader;

public sealed class CommandReaderWorker(
    ILogger<CommandReaderWorker> logger,
    CommandReaderOptions options,
    CommandReaderBus bus,
    CommandApplyService commands) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var consumer = bus.CreateConsumer(options.GroupId);
        consumer.Subscribe(KafkaTopics.OpsAgentCommands);

        logger.LogInformation(
            "OpsBound.CommandReader consuming {Topic} as group {GroupId}.",
            KafkaTopics.OpsAgentCommands,
            options.GroupId);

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
        var key = result.Message.Key ?? "";
        var payload = result.Message.Value ?? "";

        while (true)
        {
            try
            {
                await commands.ApplyAsync(payload, stoppingToken);
                break;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                attempts++;
                logger.LogWarning(
                    exception,
                    "Attempt {Attempt} of {MaxAttempts} failed for {Topic} key {Key}.",
                    attempts,
                    options.MaxAttempts,
                    result.Topic,
                    key);

                if (attempts >= options.MaxAttempts)
                {
                    await bus.PublishDeadLetterAsync(key, payload, exception.Message, attempts, stoppingToken);
                    logger.LogError("Dead-lettered command key {Key} after {Attempts} attempts.", key, attempts);
                    break;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(200 * attempts), stoppingToken);
            }
        }

        consumer.Commit(result);
    }
}
