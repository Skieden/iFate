using Xunit;

namespace iFate.Tests;

public class ConfigurationSanityTests
{
    [Fact]
    public void NewConfiguration_UsesLatestMigrationVersion()
    {
        var configuration = new Configuration();

        Assert.Equal(37, configuration.Version);
    }
}

