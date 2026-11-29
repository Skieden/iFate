using iFate.Services;
using Xunit;

namespace iFate.Core.Tests;

public sealed class SharedFateProgressDetectorTests
{
    [Theory]
    [InlineData("Incomplete")]
    [InlineData("Not complete")]
    [InlineData("Complete 5 more FATEs")]
    public void NegativeOrInstructionalTextIsNotACompletedRank(string status)
    {
        Assert.Empty(SharedFateProgressDetector.FindCompletedZones(new[] { "Urqopacha", status }, new[] { "Urqopacha" }));
        Assert.Empty(SharedFateProgressDetector.FindCompletedZones(new[]
        { new SharedFateProgressDetector.PositionedText(0, 0, "Urqopacha"), new(0, 10, status) }, new[] { "Urqopacha" }));
    }
    [Fact]
    public void FindCompletedZones_ImportsEveryCompletedCard()
    {
        string[] values =
        [
            "Shared FATE", "Urqopacha", "RANK: 4", "COMPLETE",
            "Kozama'uka", "RANK: 4", "COMPLETE",
            "Yak T'el", "RANK: 3", "12 / 20",
            "Shaaloani", "RANK: 4", "COMPLETE",
        ];
        string[] zones = ["Urqopacha", "Kozama'uka", "Yak T'el", "Shaaloani"];

        var result = SharedFateProgressDetector.FindCompletedZones(values, zones);

        Assert.Equal(3, result.Count);
        Assert.Contains("Urqopacha", result);
        Assert.Contains("Kozama'uka", result);
        Assert.Contains("Shaaloani", result);
        Assert.DoesNotContain("Yak T'el", result);
    }

    [Fact]
    public void FindCompletedZones_DoesNotLeakCompleteStatusIntoNextCard()
    {
        string[] values = ["Urqopacha", "Not yet ready", "Kozama'uka", "COMPLETE"];
        string[] zones = ["Urqopacha", "Kozama'uka"];

        var result = SharedFateProgressDetector.FindCompletedZones(values, zones);

        Assert.DoesNotContain("Urqopacha", result);
        Assert.Contains("Kozama'uka", result);
    }

    [Fact]
    public void FindCompletedZones_PositionedCards_PairsStatusesByRowAndColumn()
    {
        SharedFateProgressDetector.PositionedText[] nodes =
        [
            new(38, 125, "Urqopacha"), new(553, 125, "Kozama'uka"),
            new(332, 212, "Not yet ready."), new(914, 234, "COMPLETE"),
            new(38, 303, "Yak T'el"), new(553, 303, "Shaaloani"),
            new(398, 414, "COMPLETE"), new(914, 414, "COMPLETE"),
        ];
        string[] zones = ["Urqopacha", "Kozama'uka", "Yak T'el", "Shaaloani"];

        var result = SharedFateProgressDetector.FindCompletedZones(nodes, zones);

        Assert.DoesNotContain("Urqopacha", result);
        Assert.Contains("Kozama'uka", result);
        Assert.Contains("Yak T'el", result);
        Assert.Contains("Shaaloani", result);
    }
}
