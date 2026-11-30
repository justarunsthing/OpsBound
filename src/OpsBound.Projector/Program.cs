using OpsBound.Contracts;
using OpsBound.Contracts.Kafka;
using OpsBound.Contracts.Time;
using OpsBound.Persistence;
using OpsBound.Projector;

BritishTime.ApplyCulture();

var builder = WebApplication.CreateBuilder(args);
builder.AddOpsBoundTelemetry("OpsBound.Projector");
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(KafkaOptions.Bind(builder.Configuration));
builder.Services.AddSingleton(ProjectorOptions.Bind(builder.Configuration));
builder.Services.AddOpsBoundPersistence(builder.Configuration);
builder.Services.AddSingleton<InventoryApplyService>();
builder.Services.AddSingleton<ProjectorEvents>();
builder.Services.AddHostedService<ProjectorWorker>();

var app = builder.Build();
app.MapGet("/health", () => Results.Ok(new { status = "alive" }));
app.MapGet("/alive", () => Results.Ok(new { status = "alive" }));
app.Run();
