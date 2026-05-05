using iFate.Services.Combat;
using Xunit;

namespace iFate.Tests;

public sealed class CombatTelemetryDetailServiceTests
{
    [Theory]
    [InlineData(-5, "<10s")]
    [InlineData(-15, "10-30s")]
    [InlineData(-45, "30-60s")]
    [InlineData(-120, "1-3m")]
    [InlineData(-400, ">=3m")]
    public void BuildSessionDurationBucket_ReturnsExpectedBucket(double offsetSeconds, string expected)
    {
        var service = new CombatTelemetryDetailService();
        var bucket = service.BuildSessionDurationBucket(DateTime.UtcNow.AddSeconds(offsetSeconds));
        Assert.Equal(expected, bucket);
    }

    [Fact]
    public void BuildSessionDurationBucket_UsesUnknownForMinValue()
    {
        var service = new CombatTelemetryDetailService();
        var bucket = service.BuildSessionDurationBucket(DateTime.MinValue);
        Assert.Equal("<unknown>", bucket);
    }

    [Fact]
    public void BuildStopDetail_ContainsReasonClearAndDuration()
    {
        var service = new CombatTelemetryDetailService();
        var detail = service.BuildStopDetail(DateTime.UtcNow.AddSeconds(-20), clearInteraction: true, statusMessage: "done");
        Assert.Contains("reason=done", detail);
        Assert.Contains("outcome=clear", detail);
        Assert.Contains("clear=True", detail);
        Assert.Contains("duration=10-30s", detail);
    }

    [Theory]
    [InlineData("Combat engine switched to Wrath Combo.", false, "handoff-release")]
    [InlineData("BossMod Reborn handoff failed for Fate.", false, "failure-recovery")]
    [InlineData("FATE completed.", false, "fate-complete")]
    [InlineData("Force stop (UI)", false, "manual-stop")]
    [InlineData(null, true, "clear")]
    public void ClassifyStopOutcome_MapsExpectedOutcomes(string? message, bool clearInteraction, string expected)
    {
        var service = new CombatTelemetryDetailService();
        var outcome = service.ClassifyStopOutcome(message, clearInteraction);
        Assert.Equal(expected, outcome);
    }
}