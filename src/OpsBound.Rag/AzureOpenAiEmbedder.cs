using Azure;
using Azure.AI.OpenAI;
using OpenAI.Embeddings;

namespace OpsBound.Rag;

public sealed class AzureOpenAiEmbedder : ITextEmbedder
{
    private readonly EmbeddingClient _client;

    public AzureOpenAiEmbedder(EmbeddingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!options.UseAzure)
        {
            throw new ArgumentException("An Azure OpenAI endpoint and API key are required.", nameof(options));
        }

        _client = new AzureOpenAIClient(new Uri(options.Endpoint!), new AzureKeyCredential(options.ApiKey!))
            .GetEmbeddingClient(options.Deployment);
    }

    public async Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new ArgumentException("Text is required.", nameof(text));
        }

        var result = await _client.GenerateEmbeddingAsync(
            text,
            new EmbeddingGenerationOptions { Dimensions = EmbeddingOptions.Dimensions },
            cancellationToken);
        var vector = result.Value.ToFloats();

        if (vector.Length != EmbeddingOptions.Dimensions)
        {
            throw new InvalidOperationException(
                $"The embedding deployment returned {vector.Length} numbers. {EmbeddingOptions.Dimensions} are required.");
        }

        return vector.ToArray();
    }
}
