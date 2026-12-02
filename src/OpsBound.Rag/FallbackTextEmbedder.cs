namespace OpsBound.Rag;

/// <summary>
/// Uses the primary embedder until it fails, then uses the fallback for the rest of the process.
/// A missing Azure deployment therefore finishes Reset with the mock vectors instead of stopping.
/// </summary>
public sealed class FallbackTextEmbedder : ITextEmbedder
{
    private readonly ITextEmbedder _primary;
    private readonly ITextEmbedder _fallback;
    private int _useFallback;

    public FallbackTextEmbedder(ITextEmbedder primary, ITextEmbedder fallback)
    {
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(fallback);

        _primary = primary;
        _fallback = fallback;
    }

    public ITextEmbedder Primary => _primary;

    public ITextEmbedder Fallback => _fallback;

    public bool UsingFallback => Volatile.Read(ref _useFallback) == 1;

    public async Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default)
    {
        if (UsingFallback)
        {
            return await _fallback.EmbedAsync(text, cancellationToken);
        }

        try
        {
            return await _primary.EmbedAsync(text, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            Interlocked.Exchange(ref _useFallback, 1);
            return await _fallback.EmbedAsync(text, cancellationToken);
        }
    }
}
