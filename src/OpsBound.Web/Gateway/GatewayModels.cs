namespace OpsBound.Web.Gateway;

public sealed class ChatResult
{
    public Guid ConversationId { get; set; }

    public string Reply { get; set; } = "";

    public List<string> Citations { get; set; } = [];

    public Guid? ApprovalId { get; set; }
}

public sealed class ApprovalItem
{
    public Guid Id { get; set; }

    public string Type { get; set; } = "";

    public string Status { get; set; } = "";

    public string PayloadJson { get; set; } = "";

    public string? DecidedBy { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class ExceptionItem
{
    public Guid Id { get; set; }

    public string Type { get; set; } = "";

    public string? Sku { get; set; }

    public string? CustomerId { get; set; }

    public string Status { get; set; } = "";

    public string? SourceEventId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AuditItem
{
    public Guid Id { get; set; }

    public Guid? ConversationId { get; set; }

    public Guid? ApprovalId { get; set; }

    public string Kind { get; set; } = "";

    public string DetailJson { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class BurstResult
{
    public int Count { get; set; }

    public string StoreId { get; set; } = "";

    public string Sku { get; set; } = "";

    public int Qty { get; set; }
}

public sealed class ReorderResult
{
    public Guid ApprovalId { get; set; }

    public string Status { get; set; } = "";

    public string Type { get; set; } = "";
}

public sealed class TopicLagItem
{
    public string GroupId { get; set; } = "";

    public string Topic { get; set; } = "";

    public int Partition { get; set; }

    public long Lag { get; set; }
}

public sealed class OpsStatusResult
{
    public List<TopicLagItem> Groups { get; set; } = [];

    public long DlqRecords { get; set; }

    public string? Error { get; set; }
}

public sealed class GatewayError
{
    public string? Error { get; set; }

    public string? Detail { get; set; }
}

public static class ShopTime
{
    public static string Format(DateTimeOffset value)
    {
        return value.ToUniversalTime().ToString("dd/MM/yyyy HH:mm") + " UTC";
    }
}
