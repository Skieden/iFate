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
        => this.HasActionSubscriber<string>("BossMod.Presets.SetActive")
            || this.HasActionSubscriber<string>("BossMod.AI.SetPreset")
            || this.HasFunctionSubscriber<string>("BossMod.Presets.GetActive")
            || this.HasFunctionSubscriber<bool>("BossMod.HasActiveModule");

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

    private bool HasFunctionSubscriber<TResult>(string channel)
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<TResult>(channel);
            return subscriber.HasFunction;
        }
        catch
        {
            return false;
        }
    }

    private bool HasActionSubscriber<TArg>(string channel)
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<TArg, object>(channel);
            return subscriber.HasFunction;
        }
        catch
        {
            return false;
        }
    }

    private bool TryInvokeFunc<TResult>(string channel, out TResult result)
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<TResult>(channel);
            if (!subscriber.HasFunction)
            {
                result = default!;
                return false;
            }

            result = subscriber.InvokeFunc();
            return true;
        }
        catch
        {
            result = default!;
            return false;
        }
    }

    private bool TryInvokeAction(string channel)
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<object>(channel);
            if (!subscriber.HasFunction)
            {
                return false;
            }

            subscriber.InvokeAction();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private bool TryInvokeAction<TArg>(string channel, TArg argument)
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<TArg, object>(channel);
            if (!subscriber.HasFunction)
            {
                return false;
            }

            subscriber.InvokeAction(argument);
            return true;
        }
        catch
        {
            return false;
        }
    }
}