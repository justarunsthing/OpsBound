using Microsoft.EntityFrameworkCore;
using OpsBound.Contracts;
using OpsBound.Contracts.Time;
using OpsBound.Gateway;
using OpsBound.Persistence;

BritishTime.ApplyCulture();

var builder = WebApplication.CreateBuilder(args);
builder.AddOpsBoundTelemetry("OpsBound.Gateway");
builder.AddOpsBoundGateway();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<OpsBoundDbContext>();
    await db.Database.MigrateAsync();
}

app.MapOpsApi();
app.Run();
