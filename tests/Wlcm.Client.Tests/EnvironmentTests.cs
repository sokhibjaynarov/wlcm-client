using Xunit;

namespace Wlcm.Client.Tests;

public class EnvironmentTests
{
    [Theory]
    [InlineData("Sandbox", WlcmEnvironment.Sandbox)]
    [InlineData("sandbox", WlcmEnvironment.Sandbox)]
    [InlineData("Production", WlcmEnvironment.Production)]
    [InlineData(" PRODUCTION\n", WlcmEnvironment.Production)]
    public void TryParse_AName_IsThatEnvironment(string value, WlcmEnvironment expected)
    {
        Assert.True(WlcmEnvironments.TryParse(value, out var environment));
        Assert.Equal(expected, environment);
    }

    // Enum.TryParse would read "1" and "Sandbox,Production" as Production: a typo must never select the live environment.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("Sandbox,Production")]
    [InlineData("Sandbox Production")]
    [InlineData("prod")]
    public void TryParse_AnythingElse_IsRefused(string? value)
    {
        Assert.False(WlcmEnvironments.TryParse(value, out var environment));
        Assert.Equal(WlcmEnvironment.Sandbox, environment);
    }
}
