using Microsoft.EntityFrameworkCore;
using OpsBound.Agent;
using OpsBound.Contracts.Time;
using OpsBound.Persistence;
using OpsBound.Rag;

BritishTime.ApplyCulture();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpsBoundPersistence(builder.Configuration);
builder.Services.AddOpsBoundRag(builder.Configuration);
builder.Services.AddOpsBoundAgent(builder.Configuration);
builder.Services.AddHealthChecks()
    .AddDbContextCheck<OpsBoundDbContext>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<OpsBoundDbContext>();
    await db.Database.MigrateAsync();
}

app.MapGet("/", () => Results.Ok(new { service = "OpsBound.Gateway" }));
app.MapHealthChecks("/health");
app.MapPost("/chat", async (ChatMessageRequest request, ChatSession chat, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Message))
    {
        return Results.BadRequest(new { error = "Message is required." });
    }

    var reply = await chat.SendAsync(request.Message, cancellationToken);

    return Results.Ok(reply);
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

app.Run();

public sealed record ChatMessageRequest(string? Message);
