using Microsoft.Extensions.Configuration;

namespace OpsBound.Rag;

public sealed class EmbeddingOptions
{
    public const string SectionName = "AzureOpenAI";

    public const int Dimensions = 1536;

    public const string DefaultDeployment = "text-embedding-3-small";

    public string? Endpoint { get; init; }

    public string? ApiKey { get; init; }

    public string Deployment { get; init; } = DefaultDeployment;

    public bool UseAzure =>
        !string.IsNullOrWhiteSpace(Endpoint) && !string.IsNullOrWhiteSpace(ApiKey);

    public static EmbeddingOptions Bind(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        var deployment = section["Deployment"];

        return new EmbeddingOptions
        {
            Endpoint = section["Endpoint"],
            ApiKey = section["ApiKey"],
            Deployment = string.IsNullOrWhiteSpace(deployment) ? DefaultDeployment : deployment,
        };
    }

    public static ITextEmbedder CreateEmbedder(IConfiguration configuration)
    {
        var options = Bind(configuration);

        if (!options.UseAzure)
        {
            return new MockEmbedder();
        }

        return new FallbackTextEmbedder(new AzureOpenAiEmbedder(options), new MockEmbedder());
    }
}
