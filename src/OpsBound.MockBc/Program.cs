using OpsBound.Contracts.Time;
using OpsBound.MockBc;
using Scalar.AspNetCore;

BritishTime.ApplyCulture();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddSingleton(TimeProvider.System);

var app = builder.Build();

app.MapOpenApi();
app.MapScalarApiReference();
app.MapHealthChecks("/health");
app.MapMockBc();

app.Run();

public partial class Program;
