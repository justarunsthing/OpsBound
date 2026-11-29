namespace OpsBound.Rag;

public interface ITextEmbedder
{
    Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default);
}
