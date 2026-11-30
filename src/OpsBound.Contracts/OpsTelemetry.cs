using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace OpsBound.Contracts;

public static class OpsTelemetry
{
    public static TBuilder AddOpsBoundTelemetry<TBuilder>(this TBuilder builder, string serviceName)
        where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddOpenTelemetry()
            .WithTracing(tracing => tracing.AddSource(serviceName)
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddConsoleExporter())
            .WithMetrics(metrics => metrics.AddConsoleExporter());

        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
            logging.AddConsoleExporter();
        });

        return builder;
    }
}

public static class OpsLog
{
    public static IDisposable? Begin(
        ILogger logger,
        string? eventId = null,
        Guid? conversationId = null,
        Guid? approvalId = null)
    {
        var scope = new Dictionary<string, object>();

        if (!string.IsNullOrWhiteSpace(eventId))
        {
            scope["event_id"] = eventId;
        }

        if (conversationId is Guid conversation)
        {
            scope["conversationId"] = conversation;
        }

        if (approvalId is Guid approval)
        {
            scope["approvalId"] = approval;
        }

        return scope.Count == 0 ? null : logger.BeginScope(scope);
    }
}
