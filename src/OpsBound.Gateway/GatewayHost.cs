using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpsBound.Agent;
using OpsBound.Contracts.Kafka;
using OpsBound.Persistence;
using OpsBound.Rag;

namespace OpsBound.Gateway;

public static class GatewayHost
{
    public static void AddOpsBoundGateway(this IHostApplicationBuilder builder)
    {
        builder.Services.AddSingleton(KafkaOptions.Bind(builder.Configuration));
        builder.Services.AddOpsBoundPersistence(builder.Configuration);
        builder.Services.AddOpsBoundRag(builder.Configuration);
        builder.Services.AddOpsBoundAgent(builder.Configuration);
        builder.Services.RemoveAll<IAgentCommandPublisher>();
        builder.Services.AddSingleton<IAgentCommandPublisher, KafkaAgentCommandPublisher>();
        builder.Services.AddScoped<OpsLists>();
        builder.Services.AddSingleton<DemoBurstPublisher>();
        builder.Services.AddScoped<DemoReset>();
        builder.Services.AddScoped<DemoSetup>();
        builder.Services.AddSingleton<OpsStatusReader>();
        builder.Services.AddHealthChecks()
            .AddDbContextCheck<OpsBoundDbContext>();
    }

    public static WebApplication MapOpsApi(this WebApplication app, bool includeProbes = true, string prefix = "")
    {
        if (includeProbes)
        {
            app.MapGet("/", () => Results.Ok(new { service = "OpsBound.Gateway" }));
            app.MapHealthChecks("/health");
            app.MapGet("/alive", () => Results.Ok(new { status = "alive" }));
        }

        var api = app.MapGroup(prefix);
        api.DisableAntiforgery();

        api.MapGet("/ops/status", async (OpsStatusReader status, CancellationToken cancellationToken) =>
            Results.Ok(await status.ReadAsync(cancellationToken)));

        api.MapPost("/chat", async (ChatMessageRequest request, ChatSession chat, CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Message))
            {
                return Results.BadRequest(new { error = "Message is required." });
            }

            var reply = await chat.SendAsync(request.Message, cancellationToken);

            return Results.Ok(reply);
        });

        api.MapGet("/approvals", async (ApprovalDecider approvals, CancellationToken cancellationToken) =>
            Results.Ok(await approvals.ListPendingAsync(cancellationToken)));

        api.MapGet("/exceptions", async (OpsLists lists, int? take, CancellationToken cancellationToken) =>
            Results.Ok(await lists.ListOpenExceptionsAsync(take, cancellationToken)));

        api.MapGet("/audit", async (OpsLists lists, int? take, CancellationToken cancellationToken) =>
            Results.Ok(await lists.ListAuditAsync(take, cancellationToken)));

        api.MapPost("/demo/burst", async (DemoBurstPublisher burst, CancellationToken cancellationToken) =>
        {
            try
            {
                var count = await burst.PublishAsync(cancellationToken);

                return Results.Ok(new
                {
                    count,
                    storeId = DemoBurstPublisher.StoreId,
                    sku = DemoBurstPublisher.Sku,
                    qty = DemoBurstPublisher.SaleQty,
                });
            }
            catch (Exception)
            {
                return Results.Problem(
                    "The POS burst was not published. Redpanda must be running on localhost:19092.",
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        });

        api.MapPost("/demo/reorder", async (ReorderProposal reorder, CancellationToken cancellationToken) =>
        {
            try
            {
                var result = await reorder.ProposeAsync(cancellationToken);

                return Results.Content(result.OutputJson, "application/json");
            }
            catch (InvalidOperationException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        api.MapPost("/approvals/{id:guid}", async (
            Guid id,
            ApprovalDecisionRequest? request,
            ApprovalDecider approvals,
            CancellationToken cancellationToken) =>
        {
            if (request is null || string.IsNullOrWhiteSpace(request.Status) || string.IsNullOrWhiteSpace(request.DecidedBy))
            {
                return Results.BadRequest(new { error = "Status and decidedBy are required." });
            }

            try
            {
                var approval = await approvals.DecideAsync(id, request.Status, request.DecidedBy, cancellationToken);

                return Results.Ok(approval);
            }
            catch (ApprovalNotFoundException)
            {
                return Results.NotFound(new { error = "Approval was not found." });
            }
            catch (ApprovalAlreadyDecidedException)
            {
                return Results.Conflict(new { error = "This approval is already decided." });
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        if (app.Environment.IsDevelopment())
        {
            app.MapPost("/dev/policies/ingest", async (PolicyIndex index, string? directory, CancellationToken cancellationToken) =>
            {
                var path = string.IsNullOrWhiteSpace(directory)
                    ? PolicyIndex.FindPoliciesDirectory(app.Environment.ContentRootPath)
                    : directory;
                var files = await index.IngestDirectoryAsync(path, cancellationToken);

                return Results.Ok(new { directory = path, files });
            });

            app.MapPost("/dev/reset", async (HttpRequest request, DemoReset reset, IConfiguration configuration, CancellationToken cancellationToken) =>
            {
                if (!AllowsReset(request, configuration, out var denied))
                {
                    return denied;
                }

                return Results.Ok(await reset.ClearAsync(cancellationToken));
            }).DisableAntiforgery();

            app.MapGet("/dev/policies/search", async (PolicyIndex index, string? q, int? take, CancellationToken cancellationToken) =>
            {
                if (string.IsNullOrWhiteSpace(q))
                {
                    return Results.BadRequest(new { error = "Query is required." });
                }

                var hits = await index.SearchAsync(q, take ?? PolicyIndex.DefaultTake, cancellationToken);

                return Results.Ok(hits);
            });
        }

        return app;
    }

    private static bool AllowsReset(HttpRequest request, IConfiguration configuration, out IResult denied)
    {
        var expected = configuration[DemoResetGate.KeyName];

        if (!DemoResetGate.IsConfigured(expected))
        {
            denied = Results.NotFound();
            return false;
        }

        var given = request.Headers[DemoResetGate.HeaderName].ToString();

        if (!DemoResetGate.Allows(expected, given))
        {
            denied = Results.Unauthorized();
            return false;
        }

        denied = Results.Empty;
        return true;
    }
}

public sealed record ChatMessageRequest(string? Message);

public sealed record ApprovalDecisionRequest(string? Status, string? DecidedBy);
