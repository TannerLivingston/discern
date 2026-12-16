using Extras.Core.Updates;

namespace Extras.Core.Tests.Updates;

public class AppVersionTests
{
    [Theory]
    [InlineData("0.2.0", "0.1.0")]
    [InlineData("v0.2.0", "0.1.0")]
    [InlineData("0.1.1", "0.1.0")]
    [InlineData("1.0.0", "0.9.9")]
    [InlineData("0.10.0", "0.9.0")]
    [InlineData("1.0.0", "1.0.0-beta.2")]
    [InlineData("1.0.0-beta.2", "1.0.0-beta.1")]
    [InlineData("1.0.0-beta.10", "1.0.0-beta.9")]
    [InlineData("1.0.0-beta", "1.0.0-alpha")]
    [InlineData("1.0.0-beta.1", "1.0.0-beta")]
    [InlineData("0.2.0", "0.1.0+abc123")]
    public void A_later_version_is_newer(string candidate, string current)
    {
        Assert.True(AppVersion.IsNewer(candidate, current));
        Assert.False(AppVersion.IsNewer(current, candidate));
    }

    [Theory]
    [InlineData("0.1.0", "0.1.0")]
    [InlineData("v0.1.0", "0.1.0")]
    [InlineData("0.1.0", "0.1.0+abc123")]
    public void The_same_version_isnt_newer(string candidate, string current) =>
        Assert.False(AppVersion.IsNewer(candidate, current));

    [Theory]
    [InlineData("0.2.0", "dev")]
    [InlineData("latest", "0.1.0")]
    [InlineData("", "0.1.0")]
    [InlineData("1.2.3.4", "0.1.0")]
    public void A_version_that_cant_be_read_is_never_newer(string candidate, string current) =>
        Assert.False(AppVersion.IsNewer(candidate, current));
}
