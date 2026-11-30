extern alias Gateway;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Gateway::OpsBound.Gateway;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpsBound.Agent;
using OpsBound.Contracts.Time;
using OpsBound.Persistence;

namespace OpsBound.Tests;

public class ApprovalTests
{
    private const string ConnectionString =
        "Host=localhost;Port=5433;Database=opsbound;Username=opsbound;Password=opsbound";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [PostgresFact]
    public async Task Approve_publishes_one_command_and_reject_publishes_nothing()
    {
        var publisher = new RecordingPublisher();

        await using var factory = new WebApplicationFactory<GatewayMarker>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:OpsBound"] = ConnectionString,
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAgentCommandPublisher>();
                services.AddSingleton<IAgentCommandPublisher>(publisher);
            });
        });

        await using var scope = factory.Services.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<OpsBoundDbContext>();
        var now = BritishTime.Now(TimeProvider.System);
        var reorder = new Approval
        {
            Id = Guid.NewGuid(),
            Type = "ProposeReorder",
            PayloadJson = """{"storeId":"STORE-01","sku":"SKU-100","qty":6}""",
            Status = DraftToolExecutor.Pending,
            CreatedAt = now,
        };

        var email = new Approval
        {
            Id = Guid.NewGuid(),
            Type = "DraftCollectionsEmail",
            PayloadJson = """{"customerId":"CUST-1001","invoiceNumber":"INV-2001","body":"Draft chase"}""",
            Status = DraftToolExecutor.Pending,
            CreatedAt = now.AddMinutes(1),
        };

        db.Approvals.AddRange(reorder, email);

        await db.SaveChangesAsync();

        try
        {
            var client = factory.CreateClient();
            var pending = await client.GetFromJsonAsync<List<ApprovalView>>("/approvals", Json);
            var lowercase = await client.PostAsJsonAsync(
                $"/approvals/{reorder.Id}",
                new { status = "approved", decidedBy = "manager" },
                Json);
            var approved = await client.PostAsJsonAsync(
                $"/approvals/{reorder.Id}",
                new { status = "Approved", decidedBy = "manager" },
                Json);
            var approvedBody = await approved.Content.ReadFromJsonAsync<ApprovalView>(Json);
            var rejected = await client.PostAsJsonAsync(
                $"/approvals/{email.Id}",
                new { status = "Rejected", decidedBy = "manager" },
                Json);
            var missing = await client.PostAsJsonAsync(
                $"/approvals/{Guid.NewGuid()}",
                new { status = "Approved", decidedBy = "manager" },
                Json);
            var again = await client.PostAsJsonAsync(
                $"/approvals/{reorder.Id}",
                new { status = "Rejected", decidedBy = "manager" },
                Json);
            var remaining = await client.GetFromJsonAsync<List<ApprovalView>>("/approvals", Json);

            Assert.Equal(HttpStatusCode.BadRequest, lowercase.StatusCode);
            Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
            Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
            Assert.NotNull(pending);
            Assert.Contains(pending, item => item.Id == reorder.Id);
            Assert.Contains(pending, item => item.Id == email.Id);
            Assert.NotNull(approvedBody);
            Assert.Equal(ApprovalDecider.Approved, approvedBody.Status);
            Assert.Equal("manager", approvedBody.DecidedBy);
            Assert.NotNull(approvedBody.DecidedAt);
            Assert.Single(publisher.Commands);
            Assert.Equal(reorder.Id, publisher.Commands[0].ApprovalId);
            Assert.Equal(reorder.Id.ToString("n"), publisher.Commands[0].CommandId);
            Assert.Equal("ProposeReorder", publisher.Commands[0].CommandName);
            Assert.Equal("SKU-100", publisher.Commands[0].Sku);
            Assert.Equal(6, publisher.Commands[0].Qty);

            db.ChangeTracker.Clear();
            var savedReorder = await db.Approvals.SingleAsync(item => item.Id == reorder.Id);
            var savedEmail = await db.Approvals.SingleAsync(item => item.Id == email.Id);
            var audits = await db.AuditEvents.Where(item => item.ApprovalId == reorder.Id || item.ApprovalId == email.Id).ToListAsync();

            Assert.Equal(ApprovalDecider.Approved, savedReorder.Status);
            Assert.Equal("manager", savedReorder.DecidedBy);
            Assert.NotNull(savedReorder.DecidedAt);
            Assert.Equal(ApprovalDecider.Rejected, savedEmail.Status);
            Assert.Equal(ApprovalDecider.ApprovedKind, audits.Single(item => item.ApprovalId == reorder.Id).Kind);
            Assert.Equal(ApprovalDecider.RejectedKind, audits.Single(item => item.ApprovalId == email.Id).Kind);
            Assert.Contains(reorder.Id.ToString("n"), audits.Single(item => item.ApprovalId == reorder.Id).DetailJson, StringComparison.Ordinal);
            Assert.DoesNotContain(email.Id.ToString("n"), audits.Single(item => item.ApprovalId == email.Id).DetailJson, StringComparison.Ordinal);
            Assert.NotNull(remaining);
            Assert.DoesNotContain(remaining, item => item.Id == reorder.Id || item.Id == email.Id);
        }
        finally
        {
            db.ChangeTracker.Clear();

            var audits = await db.AuditEvents.Where(item => item.ApprovalId == reorder.Id || item.ApprovalId == email.Id).ToListAsync();
            var rows = await db.Approvals.Where(item => item.Id == reorder.Id || item.Id == email.Id).ToListAsync();

            db.AuditEvents.RemoveRange(audits);
            db.Approvals.RemoveRange(rows);

            await db.SaveChangesAsync();
        }
    }

    private sealed class RecordingPublisher : IAgentCommandPublisher
    {
        public List<PublishedCommand> Commands { get; } = [];

        public Task PublishAsync(PublishedCommand command, CancellationToken cancellationToken)
        {
            Commands.Add(command);
            return Task.CompletedTask;
        }
    }
}
