using Dalamud.Plugin;

namespace iFate.Services;

internal sealed class BossModIpcClient
{
    private readonly IDalamudPluginInterface pluginInterface;

    public BossModIpcClient(IDalamudPluginInterface pluginInterface)
    {
        this.pluginInterface = pluginInterface;
    }

    public bool IsAvailable()
        => this.SupportsPresetControl()
            || this.SupportsAiPresetControl()
            || this.SupportsActiveModuleQueries();

    public bool SupportsPresetControl()
        => IpcSubscriberHelper.GetSubscriber<string, object>(this.pluginInterface, "BossMod.Presets.SetActive") is { HasFunction: true }
            || IpcSubscriberHelper.GetSubscriber<string>(this.pluginInterface, "BossMod.Presets.GetActive") is { HasFunction: true };

    public bool SupportsAiPresetControl()
        => IpcSubscriberHelper.GetSubscriber<string, object>(this.pluginInterface, "BossMod.AI.SetPreset") is { HasFunction: true }
            || IpcSubscriberHelper.GetSubscriber<string>(this.pluginInterface, "BossMod.AI.GetPreset") is { HasFunction: true };

    public bool SupportsActiveModuleQueries()
        => IpcSubscriberHelper.GetSubscriber<bool>(this.pluginInterface, "BossMod.HasActiveModule") is { HasFunction: true }
            || IpcSubscriberHelper.GetSubscriber<string>(this.pluginInterface, "BossMod.ActiveModuleName") is { HasFunction: true };

    public bool TryHasActiveModule(out bool hasActiveModule)
        => this.TryInvokeFunc("BossMod.HasActiveModule", out hasActiveModule);

    public bool TryGetActiveModuleName(out string moduleName)
        => this.TryInvokeFunc("BossMod.ActiveModuleName", out moduleName);

    public bool TryGetActivePreset(out string presetName)
        => this.TryInvokeFunc("BossMod.Presets.GetActive", out presetName);

    public bool TrySetActivePreset(string presetName)
        => !string.IsNullOrWhiteSpace(presetName)
            && this.TryInvokeAction("BossMod.Presets.SetActive", presetName.Trim());

    public bool TryClearActivePreset()
        => this.TryInvokeAction("BossMod.Presets.ClearActive");

    public bool TryGetAiPreset(out string presetName)
        => this.TryInvokeFunc("BossMod.AI.GetPreset", out presetName);

    public bool TrySetAiPreset(string presetName)
        => this.TryInvokeAction("BossMod.AI.SetPreset", presetName ?? string.Empty);

    public bool TryClearAiPreset()
        => this.TryInvokeAction("BossMod.AI.ClearPreset")
            || this.TrySetAiPreset(string.Empty);

    private bool TryInvokeFunc<TResult>(string channel, out TResult result)
    {
        var subscriber = IpcSubscriberHelper.GetSubscriber<TResult>(this.pluginInterface, channel);
        var ok = IpcSubscriberHelper.TryInvoke(subscriber, out result);
        try { IpcTelemetry.Append(channel, Array.Empty<object>(), ok ? result : null, ok); } catch { }
        return ok;
    }

    private bool TryInvokeAction(string channel)
    {
        var subscriber = IpcSubscriberHelper.GetSubscriber<object>(this.pluginInterface, channel);
        var ok = IpcSubscriberHelper.TryInvokeAction(subscriber);
        try { IpcTelemetry.Append(channel, Array.Empty<object>(), null, ok); } catch { }
        return ok;
    }

    private bool TryInvokeAction<TArg>(string channel, TArg argument)
    {
        var subscriber = IpcSubscriberHelper.GetSubscriber<TArg, object>(this.pluginInterface, channel);
        var ok = IpcSubscriberHelper.TryInvokeAction(subscriber, argument);
        try { IpcTelemetry.Append(channel, new object[] { argument! }, null, ok); } catch { }
        return ok;
    }
}
