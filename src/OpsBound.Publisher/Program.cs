using Confluent.Kafka;
using OpsBound.Contracts.Kafka;
using OpsBound.Contracts.Time;
using OpsBound.Publisher;

BritishTime.ApplyCulture();

var request = PublisherCommands.Parse(args);
switch (request)
{
    case PublisherRequest.Help:
        Console.WriteLine(PublisherCommands.Usage);
        return 0;
    case PublisherRequest.Invalid invalid:
        Console.Error.WriteLine(invalid.Message);
        Console.Error.WriteLine(PublisherCommands.Usage);
        return 1;
}

var builder = Host.CreateApplicationBuilder([]);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(KafkaOptions.Bind(builder.Configuration));

if (request is PublisherRequest.Ready ready)
{
    builder.Services.AddSingleton<KafkaEventPublisher>();
    using var host = builder.Build();
    var publisher = host.Services.GetRequiredService<KafkaEventPublisher>();
    try
    {
        await publisher.PublishAsync(ready.Command);
        return 0;
    }
    catch (ProduceException<string, string> exception)
    {
        Console.Error.WriteLine(exception.Error.Reason);
        return 1;
    }
    finally
    {
        await publisher.DisposeAsync();
    }
}

builder.Services.AddHostedService<PublisherWorker>();
await builder.Build().RunAsync();
return 0;
