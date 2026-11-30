namespace OpsBound.Agent;

public sealed record PublishedCommand(Guid ApprovalId, string CommandId, string CommandName, string Sku, int Qty);

public interface IAgentCommandPublisher
{
    Task PublishAsync(PublishedCommand command, CancellationToken cancellationToken);
}
