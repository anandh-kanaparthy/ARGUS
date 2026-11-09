using ContractGuard.Core.Versioning;
using Xunit;

namespace ContractGuard.Tests.Versioning;

public class VersionRangeMatcherTests
{
    [Theory]
    [InlineData("43.0.0", "< 44.0.0", true)]
    [InlineData("44.0.0", "< 44.0.0", false)]
    [InlineData("44.0.0", "<= 44.0.0", true)]
    [InlineData("44.0.1", "<= 44.0.0", false)]
    [InlineData("2.1.0", ">= 2.0.0, < 3.0.0", true)]
    [InlineData("3.0.0", ">= 2.0.0, < 3.0.0", false)]
    [InlineData("1.9.9", ">= 2.0.0, < 3.0.0", false)]
    [InlineData("40.0.0", "[40.0.0, 44.0.0)", true)]
    [InlineData("44.0.0", "[40.0.0, 44.0.0)", false)]
    [InlineData("40.0.0", "40.0.0", true)]
    [InlineData("40.0.1", "40.0.0", false)]
    [InlineData(null, "< 44.0.0", false)]
    [InlineData("invalid", "< 44.0.0", false)]
    public void IsVersionAffected_ReturnsExpectedResult(string? installed, string? affected, bool expected)
    {
        var result = VersionRangeMatcher.IsVersionAffected(installed, affected);
        Assert.Equal(expected, result);
    }
}
