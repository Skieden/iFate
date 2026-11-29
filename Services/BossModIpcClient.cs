using Dalamud.Plugin.Services;
using Dalamud.Plugin;
namespace iFate.Services;
internal sealed class BossModIpcClient
{
    private readonly IIpcProvider provider;
    private readonly StandardBossModCommandClient? standard;
    public string DescribeRuntime() => this.standard?.Describe() ?? "Standard command transport unavailable";
    private readonly Func<bool>? allowProvider;
    public BossModIpcClient(IDalamudPluginInterface pi, ICommandManager commands) : this(new DefaultIpcProvider(pi))
    {
        this.standard = new StandardBossModCommandClient(commands);
        // Both forks publish BossMod.* channels; never send commands when Reborn could own them.
        this.allowProvider = () => BossModProviderPolicy.CanUse(pi.InstalledPlugins.Select(p => (p.InternalName, p.IsLoaded)));
    }
    internal BossModIpcClient(IIpcProvider provider) => this.provider = provider;
    // Call gates are name-bound and survive provider reloads, so subscribers are created once.
    private readonly Dictionary<string, object?> subscribers = new(StringComparer.Ordinal);
    private DateTime allowCheckedUtc = DateTime.MinValue;
    private bool allowed;
    private bool ProviderAllowed()
    {
        if (this.allowProvider is null) return true;
        var now = DateTime.UtcNow;
        if (now - this.allowCheckedUtc < TimeSpan.FromSeconds(2)) return this.allowed;
        this.allowCheckedUtc = now;
        try { return this.allowed = this.allowProvider(); } catch { return this.allowed = false; }
    }
    private object? Subscriber(string channel, params Type[] types)
    {
        if (!this.ProviderAllowed()) return null;
        var key = channel + "|" + string.Join(",", types.Select(t => t.FullName));
        if (this.subscribers.TryGetValue(key, out var cached)) return cached;
        try { return this.subscribers[key] = this.provider.GetSubscriber(channel, types); } catch { return null; }
    }
    private bool Standard => this.standard?.Available == true;
    private static bool Has(object? subscriber, string property)
    { try { return subscriber?.GetType().GetProperty(property)?.GetValue(subscriber) is true; } catch { return false; } }
    public bool IsAvailable() => this.SupportsPresetControl() || this.SupportsRotationPresetControl() || this.SupportsActiveModuleQueries();
    public bool SupportsPresetControl() => this.CanCommand("BossMod.Presets.SetActive") || this.Standard;
    public bool SupportsRotationPresetControl() => this.CanCommand("BossMod.AI.SetPreset");
    private bool CanCommand(string channel) => Has(this.Subscriber(channel,typeof(string),typeof(bool)),"HasFunction")
        || Has(this.Subscriber(channel,typeof(string),typeof(object)),"HasAction");
    public bool SupportsActiveModuleQueries() => Has(this.Subscriber("BossMod.HasActiveModule",typeof(bool)),"HasFunction")
        || Has(this.Subscriber("BossMod.ActiveModuleName",typeof(string)),"HasFunction");
    public bool TryHasActiveModule(out bool value) => this.Query("BossMod.HasActiveModule",out value);
    public bool TryGetActiveModuleName(out string value)
    {
        if (this.Query("BossMod.ActiveModuleName", out value)) return true;
        if (this.standard is not null && this.Standard) return this.standard.ModuleName(out value);
        value = ""; return false;
    }
    public bool TryIsAutorotationActive(out bool active)
    {
        if (this.Query("BossMod.Rotation.IsAutorotationActive", out active)) return true;
        return this.standard is not null && this.Standard && this.standard.RotationActive(out active);
    }
    public bool TryGetActivePreset(out string value)
    {
        if (Has(this.Subscriber("BossMod.Presets.GetActive", typeof(string)), "HasFunction"))
        {
            // GetActive returns null when zero or several presets are active.
            if (IpcSubscriberHelper.TryInvokeObject<string>(this.Subscriber("BossMod.Presets.GetActive", typeof(string)), out var name)) { value = name ?? ""; return true; }
        }
        if (this.standard is not null && this.Standard) return this.standard.GetActive(out value);
        value = ""; return false;
    }
    public bool TryGetRotationPreset(out string value) => this.Query("BossMod.AI.GetPreset",out value);
    public bool TrySetActivePreset(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        if (this.CanCommand("BossMod.Presets.SetActive")) return this.Command("BossMod.Presets.SetActive", name.Trim());
        return this.standard is not null && this.Standard && this.standard.SetActive(name.Trim());
    }
    public bool TryClearActivePreset()
    {
        // ClearActive reports false when nothing was active; that is still a cleared state.
        if (Has(this.Subscriber("BossMod.Presets.ClearActive", typeof(bool)), "HasFunction"))
            return this.Command("BossMod.Presets.ClearActive") || this.TryGetActivePreset(out var active) && active.Length == 0;
        return this.standard is not null && this.Standard && this.standard.ClearActive();
    }
    public bool TrySetRotationPreset(string name) => this.Command("BossMod.AI.SetPreset",name ?? "");
    public bool TryClearRotationPreset() => this.Command("BossMod.AI.ClearPreset") || this.TrySetRotationPreset("");
    public IReadOnlyList<string> GetPresetNames()
    {
        if (this.Query<List<string>>("BossMod.Presets.ListAll", out var names))
            return (names ?? []).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.Ordinal).OrderBy(n => n).ToArray();
        return this.standard is not null && this.Standard ? this.standard.PresetNames : [];
    }
    private bool Query<T>(string channel,out T value) => IpcSubscriberHelper.TryInvokeObject(this.Subscriber(channel,typeof(T)),out value);
    private bool Command(string channel)
    {
        var function = this.Subscriber(channel,typeof(bool));
        if(Has(function,"HasFunction")) return IpcSubscriberHelper.TryInvokeObject<bool>(function,out var result) && result;
        return IpcSubscriberHelper.TryInvokeActionObject(this.Subscriber(channel,typeof(object)));
    }
    private bool Command(string channel,string argument)
    {
        var function = this.Subscriber(channel,typeof(string),typeof(bool));
        if(Has(function,"HasFunction")) return IpcSubscriberHelper.TryInvokeObject<bool>(function,out var result,argument) && result;
        return IpcSubscriberHelper.TryInvokeActionObject(this.Subscriber(channel,typeof(string),typeof(object)),argument);
    }
    public bool CanClearStrategy => Has(this.Subscriber("BossMod.Presets.ClearTransientStrategy",typeof(string),typeof(string),typeof(string),typeof(bool)),"HasFunction");
    public bool SetStrategy(string preset,string module,string track,string option)
        => IpcSubscriberHelper.TryInvokeObject<bool>(this.Subscriber("BossMod.Presets.AddTransientStrategy",typeof(string),typeof(string),typeof(string),typeof(string),typeof(bool)),out var result,preset,module,track,option) && result;
    public void ClearStrategy(string preset,string module,string track)
        => IpcSubscriberHelper.TryInvokeObject<bool>(this.Subscriber("BossMod.Presets.ClearTransientStrategy",typeof(string),typeof(string),typeof(string),typeof(bool)),out _,preset,module,track);
    public bool TryGetPreset(string name, out string json)
        => IpcSubscriberHelper.TryInvokeObject<string>(this.Subscriber("BossMod.Presets.Get", typeof(string), typeof(string)), out json, name)
            && !string.IsNullOrEmpty(json);
    public bool CreatePreset(string json)
        => IpcSubscriberHelper.TryInvokeObject<bool>(this.Subscriber("BossMod.Presets.Create", typeof(string), typeof(bool), typeof(bool)), out var ok, json, false) && ok;
    public bool DeletePreset(string name) => this.Command("BossMod.Presets.Delete", name);
    public bool GenerateObstacleMap(System.Numerics.Vector3 center, float radius, out BossModObstacleJob? job)
    {
        job = null;
        var manager = this.allowProvider?.Invoke() != false ? this.standard?.ObstacleManager() : null;
        if (manager is null || StandardBossModCommandClient.GenerationTask(manager) is { IsCompleted: false }
            || !this.Query<bool>("BossMod.ObstacleMap.HasTempMap", out var existing) || existing) return false;
        if (!IpcSubscriberHelper.TryInvokeObject<bool>(this.Subscriber("BossMod.ObstacleMap.Generate", typeof(System.Numerics.Vector3),
            typeof(float), typeof(bool), typeof(bool)), out var accepted, center, radius, false) || !accepted) return false;
        if (StandardBossModCommandClient.GenerationTask(manager) is not { } task) return false;
        job = new(manager, task); return true;
    }
    public bool OwnsObstacleMap(BossModObstacleJob job)
        => this.allowProvider?.Invoke() != false && ReferenceEquals(this.standard?.ObstacleManager(), job.Manager)
            && ReferenceEquals(StandardBossModCommandClient.GenerationTask(job.Manager), job.Completion);
    public void ClearObstacleMap(BossModObstacleJob job)
    { if (job.Completion.IsCompleted && this.OwnsObstacleMap(job)) this.Command("BossMod.ObstacleMap.ClearTempMap"); }
    public bool IsObstacleMapGood(BossModObstacleJob job)
    {
        if (!this.OwnsObstacleMap(job)) return false;
        try
        {
            var type = job.Manager.GetType().GetMethod("EvaluateTempMapQuality")?.ReturnType;
            if (type is null || !IpcSubscriberHelper.TryInvokeObject<object>(this.Subscriber("BossMod.ObstacleMap.EvaluateTempMapQuality", type), out var quality)
                || quality is null) return false;
            float Read(string key) => (float)(quality.GetType().GetProperty(key)?.GetValue(quality) ?? float.NaN);
            return FarmingParityPolicy.SafeObstacleMap(Read("BlockedFraction"), Read("LargestPassableComponentFraction"),
                Read("TinyPassableComponentFraction"), Read("SpeckleFraction"),
                (int)(quality.GetType().GetProperty("PassableComponents")?.GetValue(quality) ?? 0));
        }
        catch { return false; }
    }
}
