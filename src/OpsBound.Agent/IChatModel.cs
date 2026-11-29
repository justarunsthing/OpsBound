namespace OpsBound.Agent;

public sealed record ChatToolCall(string Name, IReadOnlyDictionary<string, string?> Arguments);

public interface IChatModel
{
    Task<string> CompleteAsync(
        string userMessage,
        Func<ChatToolCall, CancellationToken, Task<string>> invokeTool,
        CancellationToken cancellationToken);
}
