using OpsBound.Agent;

namespace OpsBound.Tests;

public class ToolAllowListTests
{
    [Theory]
    [InlineData("GetOverdueInvoices", ToolKind.Read)]
    [InlineData("GetCustomer", ToolKind.Read)]
    [InlineData("GetStockLevel", ToolKind.Read)]
    [InlineData("GetOrderStatus", ToolKind.Read)]
    [InlineData("SearchPolicies", ToolKind.Read)]
    [InlineData("DraftCollectionsEmail", ToolKind.Draft)]
    [InlineData("ProposeReorder", ToolKind.Draft)]
    [InlineData("ProposeStockAdjustment", ToolKind.Draft)]
    public void Named_tools_are_allowed(string name, ToolKind kind)
    {
        var tool = AgentTools.Allow(name);

        Assert.Equal(name, tool.Name);
        Assert.Equal(kind, tool.Kind);
    }

    [Theory]
    [InlineData("SendEmail")]
    [InlineData("DeleteCustomer")]
    [InlineData("getoverdueinvoices")]
    [InlineData("")]
    public void Unknown_tools_are_refused(string name)
    {
        var exception = Assert.Throws<ToolNotAllowedException>(() => AgentTools.Allow(name));

        Assert.Equal(name, exception.Name);
    }

    [Fact]
    public void Allow_list_has_the_eight_mvp_tools()
    {
        Assert.Equal(8, AgentTools.All.Count);
        Assert.Equal(5, AgentTools.All.Count(tool => tool.Kind == ToolKind.Read));
        Assert.Equal(3, AgentTools.All.Count(tool => tool.Kind == ToolKind.Draft));
    }
}
