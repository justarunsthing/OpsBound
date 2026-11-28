namespace OpsBound.Projector;

public static class DeliveryProcessor
{
    public static async Task ProcessAsync(
        Func<CancellationToken, Task> apply,
        Func<Exception, int, CancellationToken, Task> deadLetter,
        int maxAttempts,
        Func<int, TimeSpan> delayForAttempt,
        ILogger logger,
        string topic,
        string key,
        CancellationToken cancellationToken)
    {
        var attempts = 0;

        while (true)
        {
            try
            {
                await apply(cancellationToken);

                return;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                attempts++;

                logger.LogWarning(
                    exception,
                    "Attempt {Attempt} of {MaxAttempts} failed for {Topic} key {Key}.",
                    attempts,
                    maxAttempts,
                    topic,
                    key);

                if (attempts >= maxAttempts)
                {
                    await deadLetter(exception, attempts, cancellationToken);

                    logger.LogError(
                        "Dead-lettered {Topic} key {Key} after {Attempts} attempts.",
                        topic,
                        key,
                        attempts);

                    return;
                }

                var delay = delayForAttempt(attempts);

                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, cancellationToken);
                }
            }
        }
    }
}
