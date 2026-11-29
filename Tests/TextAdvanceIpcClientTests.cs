using iFate.Services;
using Xunit;

namespace iFate.Tests;

public sealed class TextAdvanceIpcClientTests
{
    public sealed class Enable
    {
        public bool HasFunction => true;
        public bool Accept = true;
        public int Calls;
        public string? Scope;
        public TextAdvanceOptions? Options;
        public bool InvokeFunc(string scope, TextAdvanceOptions options)
        { this.Calls++; this.Scope = scope; this.Options = options; return this.Accept; }
    }
    public sealed class Disable
    {
        public bool HasFunction => true;
        public int Calls;
        public string? Scope;
        public bool InvokeFunc(string scope) { this.Calls++; this.Scope = scope; return true; }
    }
    public sealed class Provider : IIpcProvider
    {
        public Enable Enable = new(); public Disable Disable = new();
        public bool Present = true;
        public bool Paused;
        public bool Talk = true;
        public string? MissingEndpoint;
        public sealed class Query(Func<bool> value)
        { public bool HasFunction => true; public bool InvokeFunc() => value(); }
        public object? GetSubscriber(string label, params Type[] types) => !this.Present ? null : label switch
        {
            "TextAdvance.EnableExternalControl" => this.Enable, "TextAdvance.DisableExternalControl" => this.Disable,
            _ when label == this.MissingEndpoint => null,
            "TextAdvance.IsPaused" => new Query(() => this.Paused),
            "TextAdvance.GetEnableTalkSkip" => new Query(() => this.Talk),
            "TextAdvance.IsEnabled" or "TextAdvance.IsInExternalControl" or "TextAdvance.GetEnableRequestFill" or "TextAdvance.GetEnableRequestHandin" => new Query(() => true),
            _ => null,
        };
    }
    [Fact] public void EnablesTheThreeAutoFateCapabilitiesUnderOwnScopeOnce()
    {
        var provider = new Provider(); using var client = new TextAdvanceIpcClient(provider);
        Assert.True(client.TryAcquire()); Assert.True(client.TryAcquire());
        Assert.Equal(1, provider.Enable.Calls); Assert.Equal("iFate", provider.Enable.Scope);
        Assert.True(provider.Enable.Options!.EnableTalkSkip);
        Assert.True(provider.Enable.Options.EnableRequestFill);
        Assert.True(provider.Enable.Options.EnableRequestHandin);
        client.Release(); Assert.Equal("iFate", provider.Disable.Scope);
        Assert.Equal(1, provider.Disable.Calls); Assert.False(client.Armed);
    }
    [Fact] public void RejectedExternalOwnershipIsNotClaimedOrReleased()
    {
        var provider = new Provider(); provider.Enable.Accept = false;
        using var client = new TextAdvanceIpcClient(provider);
        Assert.False(client.TryAcquire()); Assert.False(client.Armed);
        client.Release(); Assert.Equal(0, provider.Disable.Calls);
    }
    [Fact] public void MissingPluginBlocksAcquisitionWithoutSendingCommands()
    {
        var provider = new Provider { Present = false }; using var client = new TextAdvanceIpcClient(provider);
        Assert.False(client.Available); Assert.False(client.TryAcquire());
        Assert.Equal(0, provider.Enable.Calls);
    }
    [Fact] public void DisposeReleasesAcceptedControlAndDoesNotToggleGlobalSettings()
    {
        var provider = new Provider(); var client = new TextAdvanceIpcClient(provider);
        Assert.True(client.TryAcquire()); client.Dispose(); client.Dispose();
        Assert.Equal(1, provider.Disable.Calls); Assert.Equal("iFate", provider.Disable.Scope);
    }
    [Fact] public void AcceptedOwnershipWithPausedTextAdvanceIsNotReady()
    {
        var provider = new Provider { Paused = true }; using var client = new TextAdvanceIpcClient(provider);
        Assert.False(client.TryAcquire()); Assert.False(client.Armed);
        Assert.Contains("paused", client.Status); Assert.Equal(1, provider.Disable.Calls);
    }
    [Fact] public void AcceptedOwnershipWithTalkDisabledIsNotReady()
    {
        var provider = new Provider { Talk = false }; using var client = new TextAdvanceIpcClient(provider);
        Assert.False(client.TryAcquire()); Assert.False(client.Armed);
        Assert.Contains("talk=False", client.Status);
    }
    [Fact] public void MissingReadinessEndpointFailsClosed()
    {
        var provider = new Provider { MissingEndpoint = "TextAdvance.IsPaused" }; using var client = new TextAdvanceIpcClient(provider);
        Assert.False(client.TryAcquire()); Assert.False(client.Armed);
    }
}
