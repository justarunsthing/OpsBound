using OpsBound.CommandReader;
using OpsBound.Contracts.Kafka;
using OpsBound.Contracts.Time;
using OpsBound.Persistence;

BritishTime.ApplyCulture();

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(KafkaOptions.Bind(builder.Configuration));
builder.Services.AddSingleton(CommandReaderOptions.Bind(builder.Configuration));
builder.Services.AddOpsBoundPersistence(builder.Configuration);
builder.Services.AddSingleton<CommandApplyService>();
builder.Services.AddSingleton<CommandReaderBus>();
builder.Services.AddHostedService<CommandReaderWorker>();

var host = builder.Build();

await using (var scope = host.Services.CreateAsyncScope())
{
    await PersistenceServiceCollectionExtensions.MigrateAsync(scope.ServiceProvider, CancellationToken.None);
}

host.Run();
