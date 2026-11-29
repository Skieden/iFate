using iFate.Services;
using Xunit;

namespace iFate.Core.Tests;

public sealed class GoldFateCompletionDetectorTests
{
    [Theory]
    [InlineData("You receive a gold rating in the FATE!")]
    [InlineData("Rating: Gold")]
    [InlineData("Gold medal awarded")]
    [InlineData("FATE complete! GOLD")]
    [InlineData("GOLD - Full credit for completion")]
    [InlineData("F.A.T.E. completed — Gold")]
    public void IsGoldCompletionMessage_AcceptsSupportedCompletionFormats(string message)
    {
        Assert.True(GoldFateCompletionDetector.IsGoldCompletionMessage(message));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Gold Saucer announcement")]
    [InlineData("Selling gold ore")]
    [InlineData("FATE complete! Silver")]
    [InlineData("The gold FATE marker is nearby")]
    public void IsGoldCompletionMessage_RejectsUnrelatedOrNonGoldMessages(string? message)
    {
        Assert.False(GoldFateCompletionDetector.IsGoldCompletionMessage(message));
    }
}
