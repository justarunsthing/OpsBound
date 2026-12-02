namespace OpsBound.Rag;

/// <summary>
/// Uses the primary embedder until it fails, then uses the fallback for the rest of the process.
/// A missing Azure deployment therefore finishes Reset with the mock vectors instead of stopping.
/// A hung Azure call is treated as a failure after <see cref="DefaultPrimaryTimeout"/>.
/// </summary>
public sealed class FallbackTextEmbedder : ITextEmbedder
{
    public static readonly TimeSpan DefaultPrimaryTimeout = TimeSpan.FromSeconds(4);

    private readonly ITextEmbedder _primary;
    private readonly ITextEmbedder _fallback;
    private readonly TimeSpan _primaryTimeout;
    private int _useFallback;

    public FallbackTextEmbedder(
        ITextEmbedder primary,
        ITextEmbedder fallback,
        TimeSpan? primaryTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(fallback);

        _primary = primary;
        _fallback = fallback;
        _primaryTimeout = primaryTimeout ?? DefaultPrimaryTimeout;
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
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_primaryTimeout);
            return await _primary.EmbedAsync(text, timeout.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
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
