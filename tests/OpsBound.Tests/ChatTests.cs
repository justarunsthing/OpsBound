extern alias Gateway;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Gateway::OpsBound.Gateway;
using OpsBound.Agent;
using OpsBound.Persistence;
using OpsBound.Rag;

namespace OpsBound.Tests;

public class ChatTests
{
    private const string ConnectionString =
        "Host=localhost;Port=5433;Database=opsbound;Username=opsbound;Password=opsbound";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Mock_model_searches_then_drafts_only_the_golden_question()
    {
        var calls = new List<string>();
        var model = new MockChatModel();
        var reply = await model.CompleteAsync(
            MockChatModel.GoldenQuestion,
            (call, _) =>
            {
                calls.Add(call.Name);

                if (call.Name == "SearchPolicies")
                {
                    return Task.FromResult(
                        """[{"chunkId":"11111111-1111-1111-1111-111111111111","fileName":"collections.md","ordinal":1,"snippet":"Harbour Market (CUST-1001) invoice INV-2001 is overdue."}]""");
                }

                return Task.FromResult(
                    """{"approvalId":"22222222-2222-2222-2222-222222222222","status":"Pending","type":"DraftCollectionsEmail"}""");
            },
            CancellationToken.None);

        var other = await model.CompleteAsync(
            "What is the weather?",
            (call, _) =>
            {
                calls.Add(call.Name);
                return Task.FromResult("{}");
            },
            CancellationToken.None);

        Assert.Equal(["SearchPolicies", "DraftCollectionsEmail"], calls);
        Assert.Contains("collections.md", reply, StringComparison.Ordinal);
        Assert.Contains("INV-2001", reply, StringComparison.Ordinal);
        Assert.Contains("only drafts a chase", other, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task Chat_cites_collections_and_leaves_a_pending_draft()
    {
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
                services.RemoveAll<ITextEmbedder>();
                services.AddSingleton<ITextEmbedder, MockEmbedder>();
                services.RemoveAll<IChatModel>();
                services.AddSingleton<IChatModel, MockChatModel>();
            });
        });

        await using var scope = factory.Services.CreateAsyncScope();
        var index = scope.ServiceProvider.GetRequiredService<PolicyIndex>();
        var db = scope.ServiceProvider.GetRequiredService<OpsBoundDbContext>();

        await index.IngestDirectoryAsync(PolicyIndex.FindPoliciesDirectory(AppContext.BaseDirectory), CancellationToken.None);

        var client = factory.CreateClient();
        ChatReply? body = null;

        try
        {
            var missing = await client.PostAsJsonAsync("/chat", new { message = "  " }, Json);
            var response = await client.PostAsJsonAsync("/chat", new { message = MockChatModel.GoldenQuestion }, Json);
            body = await response.Content.ReadFromJsonAsync<ChatReply>(Json);

            Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.NotNull(body);
            Assert.Contains("collections.md", body.Reply, StringComparison.Ordinal);
            Assert.Contains("collections.md", body.Citations);
            Assert.NotNull(body.ApprovalId);

            var approval = await db.Approvals.SingleAsync(item => item.Id == body.ApprovalId);
            var tools = await db.ToolInvocations
                .Where(item => item.ConversationId == body.ConversationId)
                .Select(item => item.Name)
                .ToListAsync();
            var audit = await db.AuditEvents.SingleAsync(item => item.ConversationId == body.ConversationId);
            using var detail = JsonDocument.Parse(audit.DetailJson);
            var chunkIds = detail.RootElement.GetProperty("chunkIds").EnumerateArray().Select(item => item.GetGuid()).ToArray();

            Assert.Equal(DraftToolExecutor.Pending, approval.Status);
            Assert.Null(approval.DecidedAt);
            Assert.Contains("SearchPolicies", tools);
            Assert.Contains("DraftCollectionsEmail", tools);
            Assert.Equal(ChatSession.CitationKind, audit.Kind);
            Assert.Equal(body.ApprovalId, audit.ApprovalId);
            Assert.True(await db.Chunks.AnyAsync(chunk => chunkIds.Contains(chunk.Id) && chunk.Document.FileName == "collections.md"));
        }
        finally
        {
            if (body is not null)
            {
                var invocations = await db.ToolInvocations.Where(item => item.ConversationId == body.ConversationId).ToListAsync();
                var events = await db.AuditEvents.Where(item => item.ConversationId == body.ConversationId).ToListAsync();
                var conversation = await db.Conversations.SingleOrDefaultAsync(item => item.Id == body.ConversationId);

                db.ToolInvocations.RemoveRange(invocations);
                db.AuditEvents.RemoveRange(events);

                if (body.ApprovalId is Guid approvalId)
                {
                    var approval = await db.Approvals.SingleOrDefaultAsync(item => item.Id == approvalId);

                    if (approval is not null)
                    {
                        db.Approvals.Remove(approval);
                    }
                }

                if (conversation is not null)
                {
                    db.Conversations.Remove(conversation);
                }

                await db.SaveChangesAsync();
            }
        }
    }
}
