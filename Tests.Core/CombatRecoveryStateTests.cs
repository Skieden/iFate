using iFate.Services;
using Xunit;

public sealed class CombatRecoveryStateTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 8, 0, 0, DateTimeKind.Utc);
    [Theory] [InlineData(RecoverableCombatProvider.BossMod)] [InlineData(RecoverableCombatProvider.RotationSolver)]
    public void FailedProviderGetsTwoBackedOffRetriesThenAlternate(RecoverableCombatProvider provider)
    {
        var state = new CombatRecoveryState();
        Assert.True(state.CanAttempt(Now));
        var first = state.Fail(provider, Now, "lost mode");
        Assert.Equal(CombatRecoveryAction.Retry, first.Action); Assert.Equal(1, first.Failures);
        Assert.False(state.CanAttempt(Now.AddSeconds(1))); Assert.True(state.CanAttempt(Now.AddSeconds(2)));
        var second = state.Fail(provider, Now.AddSeconds(2), "unavailable");
        Assert.Equal(CombatRecoveryAction.Retry, second.Action); Assert.False(state.CanAttempt(Now.AddSeconds(6)));
        var third = state.Fail(provider, Now.AddSeconds(7), "wrong job");
        Assert.Equal(CombatRecoveryAction.SwitchProvider, third.Action);
        Assert.Equal("wrong job", state.Reason); Assert.Equal(3, state.Failures(provider));
    }
    [Fact] public void ExhaustingBothProvidersStopsRatherThanCyclingForever()
    {
        var state = new CombatRecoveryState();
        foreach (var provider in Enum.GetValues<RecoverableCombatProvider>())
            for (var attempt = 0; attempt < 3; attempt++) state.Fail(provider, Now.AddSeconds(attempt * 10), "failed");
        Assert.True(state.Blocked); Assert.False(state.CanAttempt(Now.AddDays(1)));
        state.Reset(); Assert.True(state.CanAttempt(Now));
        Assert.Equal(0, state.Failures(RecoverableCombatProvider.BossMod));
        Assert.Equal(0, state.Failures(RecoverableCombatProvider.RotationSolver));
    }
    [Fact] public void NewEncounterDoesNotInheritPriorRetryBudget()
    {
        var old = new CombatRecoveryState(); old.Fail(RecoverableCombatProvider.BossMod, Now, "failed");
        var next = new CombatRecoveryState();
        Assert.True(next.CanAttempt(Now)); Assert.Equal("", next.Reason);
        Assert.Equal(0, next.Failures(RecoverableCombatProvider.BossMod));
    }
}
