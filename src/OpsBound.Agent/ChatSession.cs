using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpsBound.Contracts;
using OpsBound.Contracts.Time;
using OpsBound.Persistence;

namespace OpsBound.Agent;

public sealed record ChatReply(
    Guid ConversationId,
    string Reply,
    IReadOnlyList<string> Citations,
    Guid? ApprovalId);

public sealed class ChatSession(
    OpsBoundDbContext db,
    TimeProvider time,
    IChatModel model,
    ReadToolExecutor reads,
    DraftToolExecutor drafts,
    ILogger<ChatSession> logger)
{
    public const string CitationKind = "policy.cited";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ChatReply> SendAsync(string message, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            throw new ArgumentException("Message is required.", nameof(message));
        }

        var citations = new List<PolicyHit>();
        Guid? approvalId = null;
        var now = BritishTime.Now(time);
        var conversation = new Conversation
        {
            Id = Guid.NewGuid(),
            Title = message.Trim().Length <= 200 ? message.Trim() : message.Trim()[..200],
            CreatedAt = now,
        };

        db.Conversations.Add(conversation);
        db.Messages.Add(new Message
        {
            Id = Guid.NewGuid(),
            ConversationId = conversation.Id,
            Role = "user",
            Content = message.Trim(),
            CreatedAt = now,
        });

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        string reply;
        using (OpsLog.Begin(logger, conversationId: conversation.Id))
        {
            reply = await model.CompleteAsync(message, async (call, token) =>
        {
            var result = await ExecuteAsync(call, token);
            db.ToolInvocations.Add(new ToolInvocation
            {
                Id = Guid.NewGuid(),
                ConversationId = conversation.Id,
                Name = result.Name,
                ArgumentsJson = JsonSerializer.Serialize(call.Arguments, Json),
                ResultHash = Hash(result.OutputJson),
                CreatedAt = BritishTime.Now(time),
            });

            await db.SaveChangesAsync(token);

            citations.AddRange(ReadCitations(result));
            approvalId = ReadApproval(result) ?? approvalId;

            return result.OutputJson;

            }, cancellationToken);
        }

        using (OpsLog.Begin(logger, conversationId: conversation.Id, approvalId: approvalId))
        {
            logger.LogInformation("Chat stored a reply for {conversationId}.", conversation.Id);
        }

        db.Messages.Add(new Message
        {
            Id = Guid.NewGuid(),
            ConversationId = conversation.Id,
            Role = "assistant",
            Content = reply,
            CreatedAt = BritishTime.Now(time),
        });

        if (citations.Count > 0)
        {
            db.AuditEvents.Add(new AuditEvent
            {
                Id = Guid.NewGuid(),
                ConversationId = conversation.Id,
                ApprovalId = approvalId,
                Kind = CitationKind,
                DetailJson = JsonSerializer.Serialize(new
                {
                    chunkIds = citations.Select(hit => hit.ChunkId).Distinct().ToArray(),
                    files = citations.Select(hit => hit.FileName).Distinct().ToArray(),
                }, Json),
                CreatedAt = BritishTime.Now(time),
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ChatReply(
            conversation.Id,
            reply,
            citations.Select(hit => hit.FileName).Distinct().ToArray(),
            approvalId);
    }

    private async Task<ToolResult> ExecuteAsync(ChatToolCall call, CancellationToken cancellationToken)
    {
        var tool = AgentTools.Allow(call.Name);
        var arguments = call.Arguments ?? new Dictionary<string, string?>();

        return tool.Kind switch
        {
            ToolKind.Read => await reads.InvokeAsync(tool.Name, arguments, cancellationToken),
            ToolKind.Draft => await drafts.InvokeAsync(tool.Name, arguments, cancellationToken),
            _ => throw new ToolNotAllowedException(tool.Name),
        };
    }

    private static IReadOnlyList<PolicyHit> ReadCitations(ToolResult result)
    {
        if (result.Name != "SearchPolicies")
        {
            return [];
        }

        return JsonSerializer.Deserialize<List<PolicyHit>>(result.OutputJson, Json) ?? [];
    }

    private static Guid? ReadApproval(ToolResult result)
    {
        if (result.Name == "SearchPolicies")
        {
            return null;
        }

        using var document = JsonDocument.Parse(result.OutputJson);

        return document.RootElement.TryGetProperty("approvalId", out var id) && id.TryGetGuid(out var approval)
            ? approval
            : null;
    }

    private static string Hash(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }
}
