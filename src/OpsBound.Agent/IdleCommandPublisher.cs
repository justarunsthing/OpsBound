namespace OpsBound.Agent;

public sealed class IdleCommandPublisher : IAgentCommandPublisher
{
    public Task PublishAsync(Guid approvalId, string commandName, CancellationToken cancellationToken)
    {
        throw new InvalidOperationException("A pending draft does not publish a command.");
    }
}
