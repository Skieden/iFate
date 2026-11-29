using iFate.Services;
using Xunit;

public sealed class CompanionStanceRequestTests
{
    [Fact] public void AcknowledgementDoesNotConfirmUntilMatchingNativeStanceArrives()
    {
        var request = new CompanionStanceRequest(); var now = DateTime.UtcNow;
        request.Begin(6, now);
        request.Observe(7, true, now.AddSeconds(1)); Assert.True(request.Pending);
        request.Observe(6, true, now.AddSeconds(2)); Assert.False(request.Pending);
        Assert.Contains("confirmed by the game", request.Status);
    }
    [Fact] public void UnconfirmedStanceTimesOutWithoutClaimingSuccess()
    {
        var request = new CompanionStanceRequest(); var now = DateTime.UtcNow;
        request.Begin(6, now); request.Observe(7, true, now.AddSeconds(5));
        Assert.False(request.Pending); Assert.Contains("not confirmed", request.Status);
    }
    [Fact] public void DismissedCompanionCannotConfirmAStance()
    {
        var request = new CompanionStanceRequest(); var now = DateTime.UtcNow;
        request.Begin(6, now); request.Observe(6, false, now.AddSeconds(1));
        Assert.False(request.Pending); Assert.Contains("not confirmed", request.Status);
    }
}
