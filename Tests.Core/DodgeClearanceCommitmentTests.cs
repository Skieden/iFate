using iFate.Services;
using Xunit;

public sealed class DodgeClearanceCommitmentTests
{
    [Fact] public void ReplanningSameCastKeepsClearanceAndNextCastSamplesAgain()
    {
        var state = new DodgeClearanceCommitment(); var calls = 0;
        float Random() => ++calls == 1 ? 0 : 1;
        Assert.Equal(1, state.ForCast(10, 100, 1, Random));
        Assert.Equal(1, state.ForCast(10, 100, 2, Random));
        Assert.Equal(1, calls);
        Assert.Equal(3, state.ForCast(10, 100, .1f, Random));
        Assert.Equal(2, calls);
    }
    [Fact] public void DifferentCasterAndNewAttackSampleFreshClearance()
    {
        var state = new DodgeClearanceCommitment();
        Assert.Equal(1, state.ForCast(10, 100, 1, () => 0));
        Assert.Equal(2, state.ForCast(20, 100, 1, () => .5f));
        Assert.Equal(3, state.ForCast(20, 101, 1, () => 1));
        state.Reset();
        Assert.Equal(1.5f, state.ForCast(20, 101, 1, () => .25f));
    }
}
