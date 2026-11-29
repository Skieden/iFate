using iFate;
using iFate.Services;
using Xunit;
namespace iFate.Tests;
public sealed class LifestreamTravelContractTests
{
    [Fact] public void InstanceRequestUsesActionContractOnlyAfterAllGuardsPass()
    {
        var state = new Provider(); var ipc = new MovementIpc(state);
        Assert.True(ipc.TryChangeInstance(2)); Assert.Equal(2, state.Requested);
        state.Requested = 0; state.CanChange = false;
        Assert.False(ipc.TryChangeInstance(3)); Assert.Equal(0, state.Requested);
        state.CanChange = true; state.Busy = true;
        Assert.False(ipc.TryChangeInstance(3)); Assert.Equal(0, state.Requested);
    }
    [Theory] [InlineData(0)] [InlineData(1)] [InlineData(4)]
    public void InvalidOrCurrentInstanceNeverInvokesAction(int instance)
    {
        var state = new Provider();
        Assert.False(new MovementIpc(state).TryChangeInstance(instance)); Assert.Equal(0, state.Requested);
    }
    [Fact] public void WorldRequestHonorsProviderAcceptance()
    {
        var state = new Provider { WorldAccepted = false }; var ipc = new MovementIpc(state);
        Assert.False(ipc.TryChangeWorld(80));
        state.WorldAccepted = true; Assert.True(ipc.TryChangeWorld(80)); Assert.Equal(80u, state.World);
        state.Busy = true; state.World = 0; Assert.False(ipc.TryChangeWorld(81)); Assert.Equal(0u, state.World);
    }
    public sealed class Provider : IIpcProvider
    {
        public bool Busy, CanChange = true, WorldAccepted = true;
        public int Requested; public uint World;
        public object? GetSubscriber(string label, params Type[] types) => label switch
        {
            "Lifestream.IsBusy" => new BoolGate(() => Busy),
            "Lifestream.CanChangeInstance" => new BoolGate(() => CanChange),
            "Lifestream.GetCurrentInstance" => new IntGate(1),
            "Lifestream.GetNumberOfInstances" => new IntGate(3),
            "Lifestream.ChangeInstance" => new InstanceGate(this),
            "Lifestream.ChangeWorldById" => new WorldGate(this),
            _ => null,
        };
    }
    public sealed class BoolGate(Func<bool> value) { public bool HasFunction => true; public bool InvokeFunc() => value(); }
    public sealed class IntGate(int value) { public bool HasFunction => true; public int InvokeFunc() => value; }
    public sealed class InstanceGate(Provider state) { public bool HasAction => true; public void InvokeAction(int instance) => state.Requested = instance; }
    public sealed class WorldGate(Provider state) { public bool HasFunction => true; public bool InvokeFunc(uint world) { state.World = world; return state.WorldAccepted; } }
}
