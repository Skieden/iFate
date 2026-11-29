using iFate.Services;
using Xunit;

public sealed class HudProgressFormattingTests
{
    [Fact] public void CharacterUsesCurrentLevelAndExperienceWithBoundedProgress()
    {
        var line = HudProgressFormatting.Character("MCH", 82, 1500000, 3000000, true);
        Assert.Contains("MCH Lv.82", line.Label); Assert.Contains("50", line.Label);
        Assert.Equal(.5f, line.Fraction); Assert.Contains("XP to the next level", line.Details);
        Assert.Equal(1f, HudProgressFormatting.Character("MCH", 82, uint.MaxValue, 1, true).Fraction);
    }
    [Fact] public void MissingOrCappedExperienceNeverInventsAFullProgressBar()
    {
        var loading = HudProgressFormatting.Character("MCH", 82, 100, 1000, false);
        Assert.Contains("loading", loading.Label); Assert.Null(loading.Fraction);
        var noRequirement = HudProgressFormatting.Character("PLD", 100, 0, 0, true);
        Assert.Contains("Lv.100", noRequirement.Label); Assert.Null(noRequirement.Fraction);
        Assert.DoesNotContain("MAX", noRequirement.Label);
    }
    [Fact] public void ZoneRankShowsPerRankGoldCountRemainingAndProvisionalEta()
    {
        var rank = SharedFateRankEstimate.Calculate(10, false, 10);
        var line = HudProgressFormatting.Rank("Il Mheg", rank, "", true);
        Assert.Contains("Il Mheg", line.Label); Assert.Contains("Rank 2/3", line.Label);
        Assert.Contains("4/60", line.Label); Assert.Contains("56 left", line.Label);
        Assert.Contains("5h36m*", line.Label); Assert.Equal(4f / 60, line.Fraction);
    }
    [Fact] public void FourRankZoneMaximumAndUnknownRankAreDistinct()
    {
        var maximum = HudProgressFormatting.Rank("Urqopacha", SharedFateRankEstimate.Calculate(66, true, 20), "", false);
        Assert.Contains("Rank 4/4 MAX", maximum.Label); Assert.Equal(1f, maximum.Fraction);
        var missing = HudProgressFormatting.Rank("Zone", null, "Waiting for native rank data", false);
        Assert.Equal("Waiting for native rank data", missing.Details); Assert.Null(missing.Fraction);
        Assert.DoesNotContain("MAX", missing.Label);
    }
    [Fact] public void UnknownPaceDoesNotShowAFabricatedCountdown()
    {
        var line = HudProgressFormatting.Rank("Il Mheg", SharedFateRankEstimate.Calculate(10, false, 0), "", false);
        Assert.Contains("learning", line.Label); Assert.DoesNotContain("*", line.Label);
    }
}
