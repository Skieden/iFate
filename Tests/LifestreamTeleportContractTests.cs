using iFate;
using iFate.Services;
using Xunit;
namespace iFate.Tests;
public sealed class LifestreamTeleportContractTests
{
    [Theory] [InlineData(true)] [InlineData(false)]
    public void UsesByteSubIndexAndHonorsProviderAcceptance(bool accepted)
    {
        var provider = new Provider { Accepted = accepted };
        Assert.Equal(accepted, new MovementIpc(provider).ExecuteLifestreamTeleport(70, 2));
        Assert.Equal(1, provider.Calls); Assert.Equal(70u, provider.Aetheryte); Assert.Equal((byte)2, provider.SubIndex); Assert.Equal(0, provider.LegacyProbes);
    }
    [Theory] [InlineData(0u, 0u)] [InlineData(70u, 256u)]
    public void InvalidDestinationOrSubIndexNeverDispatches(uint aetheryte, uint subIndex)
    {
        var provider = new Provider(); Assert.False(new MovementIpc(provider).ExecuteLifestreamTeleport(aetheryte, subIndex)); Assert.Equal(0, provider.Calls);
    }
    [Fact] public void BusyProviderIsNotInterrupted()
    {
        var provider = new Provider { Busy = true }; Assert.False(new MovementIpc(provider).ExecuteLifestreamTeleport(70)); Assert.Equal(0, provider.Calls);
    }
    public sealed class Provider : IIpcProvider
    {
        public bool Accepted = true, Busy;
        public int Calls, LegacyProbes; public uint Aetheryte; public byte SubIndex;
        public object? GetSubscriber(string label, params Type[] types)
        {
            if (label == "Lifestream.IsBusy") return new BusyGate(this);
            if (label != "Lifestream.Teleport") return null;
            if (types.SequenceEqual(new[] { typeof(uint), typeof(byte), typeof(bool) })) return new TeleportGate(this);
            LegacyProbes++; return null;
        }
    }
    public sealed class BusyGate(Provider state) { public bool HasFunction => true; public bool InvokeFunc() => state.Busy; }
    public sealed class TeleportGate(Provider state)
    {
        public bool HasFunction => true;
        public bool InvokeFunc(uint aetheryte, byte subIndex) { state.Calls++; state.Aetheryte = aetheryte; state.SubIndex = subIndex; return state.Accepted; }
    }
}
