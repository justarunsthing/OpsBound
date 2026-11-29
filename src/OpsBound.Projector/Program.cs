using OpsBound.Contracts.Kafka;
using OpsBound.Contracts.Time;
using OpsBound.Persistence;
using OpsBound.Projector;

BritishTime.ApplyCulture();

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(KafkaOptions.Bind(builder.Configuration));
builder.Services.AddSingleton(ProjectorOptions.Bind(builder.Configuration));
builder.Services.AddOpsBoundPersistence(builder.Configuration);
builder.Services.AddSingleton<InventoryApplyService>();
builder.Services.AddSingleton<ProjectorEvents>();
builder.Services.AddHostedService<ProjectorWorker>();

var host = builder.Build();
host.Run();
