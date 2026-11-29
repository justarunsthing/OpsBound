using System.Text.Json;
using OpsBound.Contracts.Time;
using OpsBound.Persistence;

namespace OpsBound.Agent;

public sealed class DraftToolExecutor(OpsBoundDbContext db, TimeProvider time, IAgentCommandPublisher commands)
{
    public const string Pending = "Pending";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ToolResult> InvokeAsync(
        string name,
        IReadOnlyDictionary<string, string?> arguments,
        CancellationToken cancellationToken)
    {
        var tool = AgentTools.Allow(name);
        ArgumentNullException.ThrowIfNull(commands);

        if (tool.Kind != ToolKind.Draft)
        {
            throw new InvalidOperationException($"Tool '{name}' does not create an approval.");
        }

        var approval = new Approval
        {
            Id = Guid.NewGuid(),
            Type = name,
            PayloadJson = JsonSerializer.Serialize(Payload(name, arguments), Json),
            Status = Pending,
            CreatedAt = BritishTime.Now(time),
        };

        db.Approvals.Add(approval);

        await db.SaveChangesAsync(cancellationToken);

        return new ToolResult(name, JsonSerializer.Serialize(new
        {
            approvalId = approval.Id,
            status = approval.Status,
            type = approval.Type,
        }, Json));
    }

    private static object Payload(string name, IReadOnlyDictionary<string, string?> arguments)
    {
        return name switch
        {
            "DraftCollectionsEmail" => new
            {
                customerId = Required(arguments, "customerId"),
                invoiceNumber = Required(arguments, "invoiceNumber"),
                body = $"Draft chase for {Required(arguments, "customerId")}, invoice {Required(arguments, "invoiceNumber")}. Sending waits for approval.",
            },
            "ProposeReorder" => new
            {
                storeId = Required(arguments, "storeId"),
                sku = Required(arguments, "sku"),
                qty = RequiredInt(arguments, "qty"),
            },
            "ProposeStockAdjustment" => new
            {
                storeId = Required(arguments, "storeId"),
                sku = Required(arguments, "sku"),
                qtyDelta = RequiredInt(arguments, "qtyDelta"),
            },
            _ => throw new ToolNotAllowedException(name),
        };
    }

    private static string Required(IReadOnlyDictionary<string, string?> arguments, string key)
    {
        if (arguments.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        throw new ArgumentException($"'{key}' is required.", key);
    }

    private static int RequiredInt(IReadOnlyDictionary<string, string?> arguments, string key)
    {
        var text = Required(arguments, key);

        if (!int.TryParse(text, out var number) || (key == "qty" && number < 1))
        {
            throw new ArgumentException($"'{key}' must be a whole number.", key);
        }

        return number;
    }
}
