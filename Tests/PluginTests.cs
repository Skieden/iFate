using iFate;
using iFate.Services;
using Xunit;

namespace iFate.Tests;

public class PluginTests
{
    [Fact]
    public void CommandName_Is_Registered()
    {
        Assert.Equal("/ifate", Plugin.CommandName);
    }

    [Fact]
    public void NormalizeCollectorEndpoint_TrimsTrailingSlash()
    {
        var result = PresenceTelemetryService.NormalizeCollectorEndpoint("http://127.0.0.1:5127/");
        Assert.Equal("http://127.0.0.1:5127", result);
    }
}
