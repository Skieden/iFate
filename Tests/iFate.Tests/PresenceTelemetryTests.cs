using Xunit;
using iFate.Services;

namespace iFate.Tests;

public class PresenceTelemetryTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("http://example.com/", "http://example.com")]
    [InlineData("  https://host/path/  ", "https://host/path")]
    public void NormalizeCollectorEndpoint_TrimsAndRemovesTrailingSlash(string? input, string expected)
    {
        var actual = PresenceTelemetryService.NormalizeCollectorEndpoint(input);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(null, "unassigned")]
    [InlineData("abc", "abc")]
    [InlineData("0123456789abcdef", "01234567")]
    public void GetShortClientId_BehavesAsExpected(string? clientId, string expected)
    {
        var actual = PresenceTelemetryService.GetShortClientId(clientId);
        Assert.Equal(expected, actual);
    }
}
