using OpsBound.Contracts;
using OpsBound.Contracts.Time;
using OpsBound.MockBc;
using Scalar.AspNetCore;

BritishTime.ApplyCulture();

var builder = WebApplication.CreateBuilder(args);
builder.AddOpsBoundTelemetry("OpsBound.MockBc");

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddSingleton(TimeProvider.System);

var app = builder.Build();

app.MapOpenApi();
app.MapScalarApiReference();
app.MapHealthChecks("/health");
app.MapGet("/alive", () => Results.Ok(new { status = "alive" }));
app.MapMockBc();

app.Run();

public partial class Program;
