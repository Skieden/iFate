using System.Reflection;
using Dalamud.Plugin;
using Xunit;

namespace iFate.Tests;

public sealed class ConfigurationAuditTests
{
    [Fact]
    public void MigrationDoesNotRestartStoppedAutomation()
    {
        var config = new Configuration { Version = 31, EnableContinuousFateAutomation = false };
        config.Initialize(DispatchProxy.Create<IDalamudPluginInterface, ConfigurationProxy>());
        Assert.False(config.EnableContinuousFateAutomation);
        Assert.Equal(37, config.Version);
    }

    [Fact]
    public void ExplicitNullSavedCollectionsAreRepairedBeforeMigrations()
    {
        var config = new Configuration
        {
            Version = 0, FarmingRun = null!, ChocoboCompanion = null!,
            SightingsInbox = null!, RecentSightings = null!, LearningDatabase = null!,
            FateCompletionPatterns = null!, FateCompletions = [null!], ZoneRankPaces = [null!],
        };
        config.Initialize(DispatchProxy.Create<IDalamudPluginInterface, ConfigurationProxy>());
        Assert.NotNull(config.FarmingRun);
        Assert.NotNull(config.ChocoboCompanion);
        Assert.Empty(config.FateCompletions);
        Assert.Empty(config.ZoneRankPaces);
        Assert.NotNull(config.LearningDatabase);
        Assert.False(config.EnableContinuousFateAutomation);
    }

    public class ConfigurationProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args)
            => method?.ReturnType.IsValueType == true && method.ReturnType != typeof(void)
                ? Activator.CreateInstance(method.ReturnType) : null;
    }
}
