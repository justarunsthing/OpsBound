using OpsBound.CommandReader;
using OpsBound.Contracts;
using OpsBound.Contracts.Kafka;
using OpsBound.Contracts.Time;
using OpsBound.Persistence;

BritishTime.ApplyCulture();

var builder = WebApplication.CreateBuilder(args);
builder.AddOpsBoundTelemetry("OpsBound.CommandReader");
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(KafkaOptions.Bind(builder.Configuration));
builder.Services.AddSingleton(CommandReaderOptions.Bind(builder.Configuration));
builder.Services.AddOpsBoundPersistence(builder.Configuration);
builder.Services.AddSingleton<CommandApplyService>();
builder.Services.AddSingleton<CommandReaderBus>();
builder.Services.AddHostedService<CommandReaderWorker>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    await PersistenceServiceCollectionExtensions.MigrateAsync(scope.ServiceProvider, CancellationToken.None);
}

app.MapGet("/health", () => Results.Ok(new { status = "alive" }));
app.MapGet("/alive", () => Results.Ok(new { status = "alive" }));
app.Run();
