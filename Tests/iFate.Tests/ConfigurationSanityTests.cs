using Xunit;

namespace iFate.Tests;

public class ConfigurationSanityTests
{
    [Fact]
    public void Placeholder_Sanity()
    {
        // basic placeholder so the test project exercises the compile-time model
        Assert.True(true);
    }
}
