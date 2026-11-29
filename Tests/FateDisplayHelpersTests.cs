using System.Numerics;
using iFate.Services;
using Xunit;

namespace iFate.Tests;

public sealed class FateDisplayHelpersTests
{
    [Theory]
    [InlineData("A Beast among Men")]
    [InlineData("The Dragon Wakes")]
    [InlineData("Proto Trouble")]
    public void IsLikelyBossFate_WhenNameMatchesOverrideOrHint_ReturnsTrue(string fateName)
    {
        Assert.True(FateDisplayMath.IsLikelyBossFate(fateName));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Flower Gathering")]
    public void IsLikelyBossFate_WhenNameDoesNotMatch_ReturnsFalse(string fateName)
    {
        Assert.False(FateDisplayMath.IsLikelyBossFate(fateName));
    }

    [Fact]
    public void IsFarmPriority_WhenBonus_ReturnsTrue()
    {
        Assert.True(FateDisplayMath.IsFarmPriority(
            hasBonus: true,
            distance: 5000f,
            progressPercent: 99f,
            timeRemainingSeconds: 10,
            isLikelyBoss: false));
    }

    [Fact]
    public void ComputePriorityScore_GivesLastCallAndNearbyWeight()
    {
        var score = FateDisplayMath.ComputePriorityScore(
            hasBonus: false,
            distance: 250f,
            progressPercent: 50f,
            timeRemainingSeconds: 80,
            isLikelyBoss: false,
            isFarmPriority: false,
            preferFarmPriority: false,
            partyAware: false,
            partySize: 1);

        Assert.True(score >= 60);
    }

    [Theory]
    [InlineData(0, "Done")]
    [InlineData(42, "42s")]
    [InlineData(125, "2m 05s")]
    public void FormatTimeRemaining_FormatsCompactLabels(long seconds, string expected)
    {
        Assert.Equal(expected, FateDisplayMath.FormatTimeRemaining(seconds));
    }

    [Theory]
    [InlineData(null, 0f, 600, "Preparation")]
    [InlineData("2", 100f, 0, "Ended")]
    [InlineData("Running", 50f, 600, "Running")]
    public void NormalizeFateStateLabel_UsesReadableFallbacks(string? rawLabel, float progress, long seconds, string expected)
    {
        Assert.Equal(expected, FateDisplayMath.NormalizeFateStateLabel(rawLabel, progress, seconds));
    }

    [Fact]
    public void GetDirectionLabel_ReturnsCompassDirection()
    {
        Assert.Equal("east", FateDisplayMath.GetDirectionLabel(Vector3.Zero, new Vector3(10f, 0f, 0f)));
    }

    [Theory]
    [InlineData("Long Name", "longname")]
    [InlineData("boss-fate", "bossfate")]
    public void NormalizeLookupText_RemovesSpacingAndDashes(string input, string expected)
    {
        Assert.Equal(expected, FateDisplayMath.NormalizeLookupText(input));
    }

    [Fact]
    public void BuildFateKey_WhenFateIdExists_UsesStableApiIdentity()
    {
        var first = FateDisplayMath.BuildFateKey(959, "Localized Name", 84, new Vector3(10.4f, 2f, 20.4f), 1234);
        var moved = FateDisplayMath.BuildFateKey(959, "Different Locale", 90, new Vector3(900f, 2f, -300f), 1234);

        Assert.Equal("959:fate:1234", first);
        Assert.Equal(first, moved);
    }
}
