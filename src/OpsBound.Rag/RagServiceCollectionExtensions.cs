using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace OpsBound.Rag;

public static class RagServiceCollectionExtensions
{
    public static IServiceCollection AddOpsBoundRag(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ITextEmbedder>(_ => EmbeddingOptions.CreateEmbedder(configuration));

        services.AddScoped<PolicyIndex>();
        return services;
    }
}
