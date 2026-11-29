namespace OpsBound.Agent;

public interface IAgentCommandPublisher
{
    Task PublishAsync(Guid approvalId, string commandName, CancellationToken cancellationToken);
}
