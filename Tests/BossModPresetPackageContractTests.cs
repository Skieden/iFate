using iFate.Services;
using Xunit;

namespace iFate.Tests;

public sealed class BossModPresetPackageContractTests
{
    [Fact] public void CreationNeverOverwritesAnExistingPresetAndReturnsProviderAcknowledgement()
    {
        var provider = new Provider();
        var client = new BossModIpcClient(provider);
        Assert.True(client.CreatePreset(IFateBossModPreset.Create()));
        Assert.False(provider.Overwrite);
        Assert.Contains(IFateBossModPreset.Name, provider.Json);
        provider.Accept = false;
        Assert.False(client.CreatePreset("{}"));
    }
    [Fact] public void GetAndDeleteUsePublicPresetContracts()
    {
        var provider = new Provider();
        var client = new BossModIpcClient(provider);
        Assert.True(client.TryGetPreset("Saved", out var json)); Assert.Equal("{}", json); Assert.Equal("Saved", provider.Name);
        Assert.True(client.DeletePreset("Session")); Assert.Equal("Session", provider.Name);
    }
    [Fact] public void MissingCompletionObserverNeverStartsUnobservableMapGeneration()
    {
        var provider = new Provider();
        Assert.False(new BossModIpcClient(provider).GenerateObstacleMap(default, 80, out var job));
        Assert.Null(job); Assert.Equal(0, provider.Calls);
    }
    public sealed class Provider : IIpcProvider
    {
        public bool Accept = true, Overwrite; public string Json = "", Name = ""; public int Calls;
        public object? GetSubscriber(string label, params Type[] types)
        {
            this.Calls++;
            return label switch { "BossMod.Presets.Create" => new Create(this), "BossMod.Presets.Get" => new Get(this),
                "BossMod.Presets.Delete" => new Delete(this), _ => null };
        }
    }
    public sealed class Create(Provider p)
    {
        public bool HasFunction => true;
        public bool InvokeFunc(string json, bool overwrite) { p.Json = json; p.Overwrite = overwrite; return p.Accept; }
    }
    public sealed class Get(Provider p)
    {
        public bool HasFunction => true;
        public string InvokeFunc(string name) { p.Name = name; return "{}"; }
    }
    public sealed class Delete(Provider p)
    {
        public bool HasFunction => true;
        public bool InvokeFunc(string name) { p.Name = name; return p.Accept; }
    }
}
