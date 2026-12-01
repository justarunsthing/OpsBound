extern alias CommandReader;
extern alias Gateway;
extern alias MockBc;
extern alias Projector;

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using OpsBound.Agent;
using OpsBound.Contracts;
using CommandReader::OpsBound.CommandReader;
using OpsBound.Contracts.Time;
using Gateway::OpsBound.Gateway;
using MockBc::OpsBound.MockBc;
using OpsBound.Persistence;
using Projector::OpsBound.Projector;
using OpsBound.Web;
using OpsBound.Web.Components;
using OpsBound.Web.Gateway;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("en-GB");
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("en-GB");
BritishTime.ApplyCulture();

var builder = WebApplication.CreateBuilder(args);
builder.AddOpsBoundTelemetry("OpsBound.Web");
builder.AddOpsBoundGateway();
builder.Services.AddSingleton(ProjectorOptions.Bind(builder.Configuration));
builder.Services.AddSingleton(CommandReaderOptions.Bind(builder.Configuration));
builder.Services.AddSingleton<InventoryApplyService>();
builder.Services.AddSingleton<ProjectorEvents>();
builder.Services.AddSingleton<CommandApplyService>();
builder.Services.AddSingleton<CommandReaderBus>();
builder.Services.AddHostedService<ProjectorWorker>();
builder.Services.AddHostedService<CommandReaderWorker>();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddHttpClient<GatewayClient>((sp, client) =>
{
    var baseUrl = sp.GetRequiredService<IConfiguration>()["Gateway:BaseUrl"];
    client.BaseAddress = string.IsNullOrWhiteSpace(baseUrl) ? SelfUri.For(sp) : new Uri(baseUrl);
});

if (string.IsNullOrWhiteSpace(builder.Configuration["MockBc:BaseUrl"]))
{
    builder.Services.AddHttpClient<IInvoiceSource, MockBcClient>((sp, client) =>
    {
        client.BaseAddress = SelfUri.For(sp);
    });
}

builder.Services.AddScoped<DemoSiteReset>();
builder.Services.AddScoped<ResetDialog>();
builder.Services.AddSingleton(new ConsoleOperator(
    builder.Configuration["Ops:DecidedBy"],
    builder.Configuration["Ops:Role"]));

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<OpsBoundDbContext>();
    await db.Database.MigrateAsync();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseAntiforgery();

app.MapOpsApi(includeProbes: false, prefix: "/api");
app.MapMockBc(includeServiceRoot: false);
app.MapHealthChecks("/health");
app.MapGet("/alive", () => Results.Ok(new { status = "alive" }));
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
