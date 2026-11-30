using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace OpsBound.Agent;

public static class AgentServiceCollectionExtensions
{
    public const string MockBcBaseUrlKey = "MockBc:BaseUrl";

    public const string DefaultMockBcBaseUrl = "http://localhost:5242";

    public static IServiceCollection AddOpsBoundAgent(this IServiceCollection services, IConfiguration configuration)
    {
        var baseUrl = configuration[MockBcBaseUrlKey];

        services.AddLogging();
        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpClient<IInvoiceSource, MockBcClient>(client =>
        {
            client.BaseAddress = new Uri(string.IsNullOrWhiteSpace(baseUrl) ? DefaultMockBcBaseUrl : baseUrl);
        });
        services.AddScoped<IStockSource, ProjectedStockSource>();
        services.AddScoped<IPolicySource, PolicySearchSource>();
        services.AddScoped<ReadToolExecutor>();
        services.AddSingleton<IAgentCommandPublisher, IdleCommandPublisher>();
        services.AddScoped<DraftToolExecutor>();
        services.AddScoped<ApprovalDecider>();
        services.AddScoped<ReorderProposal>();
        services.AddSingleton<IChatModel, MockChatModel>();
        services.AddScoped<ChatSession>();

        return services;
    }
}
