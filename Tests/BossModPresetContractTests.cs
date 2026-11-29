using iFate.Services;
using Xunit;
namespace iFate.Tests;
public sealed class BossModPresetContractTests
{
    [Theory][InlineData(true)][InlineData(false)]
    public void BooleanSetterReportsActualResultWithoutActionFallback(bool result)
    {
        var provider = new Provider { Result=result };
        Assert.Equal(result,new BossModIpcClient(provider).TrySetActivePreset("FATE Farmer"));
        Assert.Equal(1,provider.FunctionCalls); Assert.Equal(0,provider.ActionCalls);
        Assert.Equal("FATE Farmer",provider.Argument);
    }
    [Fact] public void LegacyActionSetterRemainsSupported()
    {
        var provider = new Provider { Legacy=true };
        Assert.True(new BossModIpcClient(provider).TrySetActivePreset("Legacy"));
        Assert.Equal(0,provider.FunctionCalls); Assert.Equal(1,provider.ActionCalls);
    }
    [Fact] public void PresetOptionsUseReportedNamesOnly()
        => Assert.Equal(new[] {"A preset","Z preset"},new BossModIpcClient(new Provider()).GetPresetNames());
    public sealed class Provider : IIpcProvider
    {
        public bool Result=true,Legacy; public int FunctionCalls,ActionCalls; public string? Argument;
        public object? GetSubscriber(string label,params Type[] types)
            => label.EndsWith("ListAll") ? new Names() : new Gate(this,types.Last()==typeof(bool));
    }
    public sealed class Names
    {
        public bool HasFunction => true;
        public List<string> InvokeFunc() => ["Z preset","A preset","A preset",""];
    }
    public sealed class Gate(Provider state,bool boolean)
    {
        public bool HasFunction => boolean && !state.Legacy;
        public bool HasAction => !boolean && state.Legacy;
        public bool InvokeFunc(string value) { state.FunctionCalls++; state.Argument=value; return state.Result; }
        public void InvokeAction(string value) { state.ActionCalls++; state.Argument=value; }
    }
}
