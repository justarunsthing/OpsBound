namespace OpsBound.Agent;

public enum ToolKind
{
    Read,
    Draft,
}

public sealed record AgentTool(string Name, ToolKind Kind);

public sealed class ToolNotAllowedException(string name)
    : Exception($"Tool '{name}' is not on the allow-list.")
{
    public string Name { get; } = name;
}

public static class AgentTools
{
    public static readonly IReadOnlyList<AgentTool> All =
    [
        new("GetOverdueInvoices", ToolKind.Read),
        new("GetCustomer", ToolKind.Read),
        new("GetStockLevel", ToolKind.Read),
        new("GetOrderStatus", ToolKind.Read),
        new("SearchPolicies", ToolKind.Read),
        new("DraftCollectionsEmail", ToolKind.Draft),
        new("ProposeReorder", ToolKind.Draft),
        new("ProposeStockAdjustment", ToolKind.Draft),
    ];

    public static AgentTool Allow(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ToolNotAllowedException(name ?? "");
        }

        var tool = All.FirstOrDefault(item => item.Name == name);

        if (tool is null)
        {
            throw new ToolNotAllowedException(name);
        }

        return tool;
    }
}
