namespace OpsBound.Agent;

public sealed class IdleCommandPublisher : IAgentCommandPublisher
{
    public Task PublishAsync(PublishedCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        throw new InvalidOperationException("A pending draft does not publish a command.");
    }
}
