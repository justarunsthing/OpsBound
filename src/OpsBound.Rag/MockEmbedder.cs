using System.Security.Cryptography;
using System.Text;

namespace OpsBound.Rag;

/// <summary>
/// Builds a 1536-number vector from the words in the text. The same text always produces the same vector.
/// Shared words pull two vectors closer together. No network call is made.
/// </summary>
public sealed class MockEmbedder : ITextEmbedder
{
    public Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(text))
        {
            throw new ArgumentException("Text is required.", nameof(text));
        }

        var vector = new float[EmbeddingOptions.Dimensions];
        var tokens = 0;

        foreach (var token in Tokens(text))
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
            var bucket = BitConverter.ToInt32(hash, 0);
            var index = (bucket & int.MaxValue) % EmbeddingOptions.Dimensions;
            vector[index] += (hash[4] & 1) == 0 ? 1f : -1f;
            tokens++;
        }

        if (tokens == 0)
        {
            throw new ArgumentException("Text must contain a letter or a digit.", nameof(text));
        }

        var norm = MathF.Sqrt(vector.Sum(value => value * value));

        for (var i = 0; i < vector.Length; i++)
        {
            vector[i] /= norm;
        }

        return Task.FromResult(vector);
    }

    private static IEnumerable<string> Tokens(string text)
    {
        var current = new StringBuilder();

        foreach (var character in text)
        {
            if (char.IsLetterOrDigit(character))
            {
                current.Append(char.ToLowerInvariant(character));
                continue;
            }

            if (current.Length > 0)
            {
                yield return current.ToString();
                current.Clear();
            }
        }

        if (current.Length > 0)
        {
            yield return current.ToString();
        }
    }
}
