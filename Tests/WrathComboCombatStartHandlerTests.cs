using iFate.Services.Combat.Backends;
using Xunit;

namespace iFate.Tests;

public sealed class WrathComboCombatStartHandlerTests
{
    [Fact]
    public void MissingJobRotationReleasesLeaseInsteadOfPretendingCombatIsReady()
    {
        var released=false;
        var handler=new WrathComboCombatStartHandler(()=> (true,Guid.NewGuid()),(_,_,_)=>true,(_,_)=>true,
            ()=> (true,true),_=>false,_=>{released=true;return true;});
        Assert.False(handler.TryStart(false,false).Started);
        Assert.True(released);
    }

    [Fact]
    public void TryStart_ReturnsFailureMessage_WhenLeaseNotGranted()
    {
        var handler = new WrathComboCombatStartHandler(
            registerForLease: () => (false, Guid.Empty),
            setConfigBool: (_, _, _) => true,
            setAutoRotationState: (_, _) => true,
            getAutoRotationState: () => (true, true),
            setCurrentJobReady: _ => true,
            releaseControl: _ => true);

        var result = handler.TryStart(includeNpcs: true, onlyAttackInCombat: false);

        Assert.False(result.Started);
        Assert.Contains("did not grant a control lease", result.FailureMessage);
        Assert.Null(result.Lease);
    }

    [Fact]
    public void TryStart_ReleasesLeaseAndReturnsFlags_WhenConfigApplyFails()
    {
        var released = false;
        var lease = Guid.NewGuid();
        var handler = new WrathComboCombatStartHandler(
            registerForLease: () => (true, lease),
            setConfigBool: (_, key, _) => key != "IncludeNPCs",
            setAutoRotationState: (_, _) => true,
            getAutoRotationState: () => (true, true),
            setCurrentJobReady: _ => true,
            releaseControl: _ =>
            {
                released = true;
                return true;
            });

        var result = handler.TryStart(includeNpcs: true, onlyAttackInCombat: true);

        Assert.False(result.Started);
        Assert.True(released);
        Assert.False(result.ProfileReady);
        Assert.True(result.AutoRotationReady);
        Assert.True(result.CurrentJobReady);
        Assert.Null(result.Lease);
    }

    [Fact]
    public void TryStart_ReturnsLease_WhenAllStepsSucceed()
    {
        var lease = Guid.NewGuid();
        var handler = new WrathComboCombatStartHandler(
            registerForLease: () => (true, lease),
            setConfigBool: (_, _, _) => true,
            setAutoRotationState: (_, _) => true,
            getAutoRotationState: () => (true, true),
            setCurrentJobReady: _ => true,
            releaseControl: _ => true);

        var result = handler.TryStart(includeNpcs: false, onlyAttackInCombat: false);

        Assert.True(result.Started);
        Assert.Equal(lease, result.Lease);
    }
}
