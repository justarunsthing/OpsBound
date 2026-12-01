extern alias Gateway;

using Gateway::OpsBound.Gateway;

namespace OpsBound.Tests;

public class DemoResetGateTests
{
    [Fact]
    public void An_empty_key_does_not_open_the_reset()
    {
        Assert.False(DemoResetGate.IsConfigured(null));
        Assert.False(DemoResetGate.IsConfigured("  "));
        Assert.False(DemoResetGate.Allows(null, "secret"));
    }

    [Fact]
    public void Only_the_matching_header_opens_the_reset()
    {
        Assert.True(DemoResetGate.Allows("secret", "secret"));
        Assert.False(DemoResetGate.Allows("secret", "other"));
        Assert.False(DemoResetGate.Allows("secret", null));
    }
}
