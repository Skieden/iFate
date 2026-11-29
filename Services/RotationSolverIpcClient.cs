using System.Reflection;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;

namespace iFate.Services;

internal sealed class RotationSolverIpcClient : IDisposable
{
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly Action<string>? reportFailure;
    private readonly object syncRoot = new();
    private Type? stateCommandType;
    private MethodInfo? getIpcSubscriberMethod;
    private bool initialized;
    private DateTime lastResolutionUtc = DateTime.MinValue;
    private readonly ICallGateSubscriber<uint, object>? nextActionSubscriber;
    private object? traceSetting;
    private PropertyInfo? traceValue;
    private bool previousTraceValue;
    private DateTime traceUntil;
    public uint NextActionId { get; private set; }
    public string LastExecutionSummary { get; private set; } = "No execution observation yet";
    public string DescribeRuntimeState()
    {
        if (!this.EnsureLoaded() || this.stateCommandType is null) return "Provider type unavailable";
        try
        {
            var data = this.stateCommandType.Assembly.GetType("RotationSolver.Engine.State.DataCenter");
            if (data is null) return "Runtime diagnostics unavailable on this provider version";
            object? Read(string name) => data.GetProperty(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null);
            this.LastExecutionSummary = $"Last executed: {Read("LastAction")} | age {Read("TimeSinceLastAction")} | GCD remaining {Read("DefaultGCDRemain")}s";
            if (this.traceSetting is not null && DateTime.UtcNow >= this.traceUntil) this.RestoreTrace();
            var rotation = Read("CurrentRotation");
            var actions = (rotation?.GetType().GetProperty("AllActions")?.GetValue(rotation) as System.Collections.IEnumerable)?
                .Cast<object>().Where(a => a.GetType().FullName == "RotationSolver.Engine.Actions.BaseAction").ToArray() ?? [];
            var disabled = actions.Where(a => a.GetType().GetProperty("IsEnabled")?.GetValue(a) is false)
                .Select(a => a.GetType().GetProperty("Name")?.GetValue(a)?.ToString() ?? "unknown");
            var coverage = $"RotationJob={rotation?.GetType().GetProperty("Job")?.GetValue(rotation)}, JobActions={actions.Length}, DisabledActions=[{string.Join(", ", disabled)}]";
            object? RotationRead(string name) => rotation?.GetType().GetProperty(name)?.GetValue(rotation);
            var tracer = this.stateCommandType.Assembly.GetType("RotationSolver.Engine.Helpers.ActionTracer");
            var trace = tracer?.GetProperty("LastFrameSummary", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null)?.ToString();
            if (trace?.Length > 6000) trace = trace[^6000..];
            return $"State={Read("State")}, Manual={Read("IsManual")}, Henched={Read("IsHenched")}, TargetFreely={Read("TargetFreelyEnabled")}, Hostiles={Read("CurrentTargetToHostileType")}, {coverage}, Rotation={rotation?.GetType().FullName ?? "none"}, Enabled={RotationRead("IsEnabled")}, Valid={RotationRead("IsValid")}, Reason={RotationRead("WhyNotValid")}, LastAction={Read("LastAction")}, LastGCD={Read("LastGCD")}, SinceLastAction={Read("TimeSinceLastAction")}, GCDRemaining={Read("DefaultGCDRemain")}, Trace={trace}";
        }
        catch (Exception ex) { return ex.GetBaseException().Message; }
    }

    public RotationSolverIpcClient(IDalamudPluginInterface pluginInterface, Action<string>? reportFailure = null)
    {
        this.pluginInterface = pluginInterface;
        this.reportFailure = reportFailure;
        try
        {
            this.nextActionSubscriber = pluginInterface.GetIpcSubscriber<uint, object>("RotationSolverReborn.ActionUpdater.NextActionChanged");
            this.nextActionSubscriber.Subscribe(this.OnNextAction);
        }
        catch { }
    }

    private void OnNextAction(uint actionId) => this.NextActionId = actionId;

    public void Dispose()
    {
        try { this.RestoreTrace(); }
        finally { try { this.nextActionSubscriber?.Unsubscribe(this.OnNextAction); } catch { } }
    }

    public bool? HasAutoModeOwnership()
    {
        if (!this.EnsureLoaded() || this.stateCommandType is null) return null;
        var data = this.stateCommandType.Assembly.GetType("RotationSolver.Engine.State.DataCenter");
        if (data is null) return null;
        try
        {
            object? Read(string name) => data.GetProperty(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null);
            return Read("State") is true && Read("IsManual") is false && Read("TargetFreelyEnabled") is false;
        }
        catch { return null; }
    }

    public bool StartActionTrace()
    {
        if (!this.EnsureLoaded() || this.stateCommandType is null) return false;
        try
        {
            this.RestoreTrace();
            var service = this.stateCommandType.Assembly.GetType("RotationSolver.Engine.Service");
            var config = service?.GetProperty("Config", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null);
            this.traceSetting = config?.GetType().GetProperty("EnableActionTracer")?.GetValue(config);
            this.traceValue = this.traceSetting?.GetType().GetProperty("Value");
            if (this.traceValue?.GetValue(this.traceSetting) is not bool previous) return false;
            this.previousTraceValue = previous;
            this.traceUntil = DateTime.UtcNow.AddSeconds(20);
            this.traceValue.SetValue(this.traceSetting, true);
            return true;
        }
        catch { this.RestoreTrace(); return false; }
    }

    private void RestoreTrace()
    {
        try { if (this.traceSetting is not null) this.traceValue?.SetValue(this.traceSetting, this.previousTraceValue); }
        finally { this.traceSetting = null; this.traceValue = null; }
    }

    public string[] GetSupportedSpecialCommands()
    {
        if (!this.EnsureLoaded() || this.stateCommandType is null) return [];
        var type = this.stateCommandType.Assembly.GetType(this.stateCommandType.Namespace + ".SpecialCommandType");
        return type is { IsEnum: true } ? Enum.GetNames(type) : [];
    }

    public bool TryRequestSpecial(string command, float duration)
    {
        if (!this.EnsureLoaded() || this.stateCommandType is null || !float.IsFinite(duration) || duration <= 0)
            return this.Failed($"Special state {command}: provider unresolved or invalid duration {duration}.");
        try
        {
            var specialType = this.stateCommandType.Assembly.GetType(this.stateCommandType.Namespace + ".SpecialCommandType");
            if (specialType is not { IsEnum: true } || !Enum.IsDefined(specialType, command)) return this.Failed($"Special state {command}: unsupported command type.");
            var method = typeof(IDalamudPluginInterface).GetMethods().First(m => m.Name == "GetIpcSubscriber"
                && m.IsGenericMethodDefinition && m.GetGenericArguments().Length == 3 && m.GetParameters().Length == 1);
            var subscriber = method.MakeGenericMethod(specialType, typeof(float), typeof(object)).Invoke(this.pluginInterface,
                ["RotationSolverReborn.TriggerSpecialStateWithDuration"]);
            if (subscriber is null || !IsSubscriberAvailable(subscriber)) return this.Failed($"Special state {command}: IPC subscriber unavailable.");
            var invoke = subscriber.GetType().GetMethod("InvokeAction", [specialType, typeof(float)]);
            if (invoke is null) return this.Failed($"Special state {command}: InvokeAction unavailable.");
            invoke.Invoke(subscriber, [Enum.Parse(specialType, command), Math.Clamp(duration, .5f, 10f)]);
            return true;
        }
        catch { return false; }
    }

    public bool IsRotationReadyForJob(uint jobId, out string reason)
    {
        reason = "Waiting for RSR to load the current job rotation";
        if (!this.EnsureLoaded() || this.stateCommandType is null || jobId == 0) return false;
        try
        {
            var data = this.stateCommandType.Assembly.GetType("RotationSolver.Engine.State.DataCenter");
            var rotation = data?.GetProperty("CurrentRotation", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null);
            if (rotation is null) return false;
            var type = rotation.GetType();
            var jobs = new HashSet<uint>();
            if (type.GetProperty("Job")?.GetValue(rotation) is { } job) jobs.Add(Convert.ToUInt32(job));
            foreach (var attribute in type.GetCustomAttributes(true).Where(a => a.GetType().Name == "JobsAttribute"))
                if (attribute.GetType().GetProperty("Jobs")?.GetValue(attribute) is System.Collections.IEnumerable supported)
                    foreach (var value in supported) jobs.Add(Convert.ToUInt32(value));
            if (!jobs.Contains(jobId)) { reason = $"RSR rotation {type.Name} does not match current job {jobId}; waiting for job rotation change"; return false; }
            if (type.GetProperty("IsEnabled")?.GetValue(rotation) is not true) { reason = $"RSR rotation {type.Name} is disabled"; return false; }
            if (type.GetProperty("IsValid")?.GetValue(rotation) is not true) { reason = $"RSR rotation {type.Name} is invalid: {type.GetProperty("WhyNotValid")?.GetValue(rotation)}"; return false; }
            reason = $"RSR Auto: {type.Name}, job {jobId}; full provider rotation";
            return true;
        }
        catch (Exception ex) { reason = "RSR job validation: " + ex.GetBaseException().Message; return false; }
    }
    public bool IsAvailable()
        => this.HasActionSubscriber<string>("RotationSolverReborn.Test")
            || this.SupportsModeSwitching();

    public bool TryGetActionAge(out TimeSpan age)
    {
        age = default;
        try
        {
            if (!this.EnsureLoaded() || this.stateCommandType is null) return false;
            var data = this.stateCommandType.Assembly.GetType("RotationSolver.Engine.State.DataCenter");
            if (data?.GetProperty("TimeSinceLastAction", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) is not TimeSpan elapsed
                || elapsed < TimeSpan.Zero) return false;
            age = elapsed; return true;
        }
        catch { return false; }
    }

    public bool SupportsModeSwitching()
        => this.EnsureLoaded()
            && this.stateCommandType is not null
            && this.HasDynamicActionSubscriber("RotationSolverReborn.ChangeOperatingMode", this.stateCommandType);

    public bool TrySetAutoMode()
        => this.TrySetAutoOverrides() || this.TrySetOperatingMode("Auto");


    private bool TrySetAutoOverrides()
    {
        if (!this.EnsureLoaded() || this.stateCommandType is null) return false;
        try
        {
            var assembly = this.stateCommandType.Assembly;
            var hostile = assembly.GetType(this.stateCommandType.Namespace + ".TargetHostileType");
            var setting = assembly.GetType(this.stateCommandType.Namespace + ".SettingOverride");
            if (hostile is null || setting is null) return false;
            var types = new[] { this.stateCommandType, hostile, setting, setting, setting };
            var method = typeof(IDalamudPluginInterface).GetMethods().First(m => m.Name == "GetIpcSubscriber"
                && m.IsGenericMethodDefinition && m.GetGenericArguments().Length == 6 && m.GetParameters().Length == 1);
            var subscriber = method.MakeGenericMethod([.. types, typeof(object)]).Invoke(this.pluginInterface,
                ["RotationSolverReborn.ChangeOperatingModeWithOverrides"]);
            if (subscriber is null || !IsSubscriberAvailable(subscriber)) return false;
            var invoke = subscriber.GetType().GetMethod("InvokeAction", types);
            if (invoke is null) return false;
            invoke.Invoke(subscriber, [Enum.Parse(this.stateCommandType, "Auto"),
                Enum.Parse(hostile, "AllTargetsCanAttack"), Enum.Parse(setting, "ForceOff"),
                Enum.Parse(setting, "ForceOff"), Enum.Parse(setting, "UseSetting")]);
            return true;
        }
        catch (Exception ex) { return this.Failed("Auto overrides: " + ex.GetBaseException().Message); }
    }

    public bool TryGetAutorotationActive(out bool active)
    {
        try { active = this.pluginInterface.GetIpcSubscriber<bool>("RotationSolverReborn.AutorotationActive").InvokeFunc(); return true; }
        catch { active = false; return false; }
    }

    public bool TrySetOffMode()
        => this.TrySetOperatingMode("Off");

    public bool TrySetOperatingMode(string modeName)
    {
        if (!this.EnsureLoaded() || this.stateCommandType is null || string.IsNullOrWhiteSpace(modeName))
        {
            return false;
        }

        try
        {
            var mode = Enum.Parse(this.stateCommandType, modeName.Trim(), ignoreCase: true);
            return this.TryInvokeDynamicAction("RotationSolverReborn.ChangeOperatingMode", this.stateCommandType, mode);
        }
        catch
        {
            return false;
        }
    }

    private bool EnsureLoaded()
    {
        lock (this.syncRoot)
        {
            var now = DateTime.UtcNow;
            if ((now - this.lastResolutionUtc).TotalSeconds < 1d)
                return this.initialized;
            this.lastResolutionUtc = now;
            this.stateCommandType = RotationSolverModeTypeResolver.Resolve(AppDomain.CurrentDomain.GetAssemblies());
            this.getIpcSubscriberMethod = typeof(IDalamudPluginInterface)
                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(method => method.Name == "GetIpcSubscriber"
                    && method.IsGenericMethodDefinition
                    && method.GetGenericArguments().Length == 2
                    && method.GetParameters() is var parameters
                    && parameters.Length == 1
                    && parameters[0].ParameterType == typeof(string));

            var ok = this.stateCommandType is not null && this.getIpcSubscriberMethod is not null;
            this.initialized = ok;
            return ok;
        }
    }

    private bool HasActionSubscriber<TArg>(string channel)
    {
        try
        {
            var subscriber = this.pluginInterface.GetIpcSubscriber<TArg, object>(channel);
            return IsSubscriberAvailable(subscriber);
        }
        catch
        {
            return false;
        }
    }

    private bool HasDynamicActionSubscriber(string channel, Type argumentType)
    {
        try
        {
            var subscriber = this.CreateDynamicActionSubscriber(channel, argumentType);
            return subscriber is not null && IsSubscriberAvailable(subscriber);
        }
        catch
        {
            return false;
        }
    }

    private bool TryInvokeDynamicAction(string channel, Type argumentType, object argument)
    {
        try
        {
            var subscriber = this.CreateDynamicActionSubscriber(channel, argumentType);
            if (subscriber is null || !IsSubscriberAvailable(subscriber))
            {
                return this.Failed($"{channel}: IPC subscriber unavailable; argument={argument}.");
            }

            var invokeMethod = subscriber.GetType().GetMethod("InvokeAction", [argumentType]);
            if (invokeMethod is null)
            {
                return this.Failed($"{channel}: InvokeAction signature unavailable.");
            }

            try
            {
                _ = invokeMethod.Invoke(subscriber, [argument]);
                return true;
            }
            catch
            {
                return false;
            }
        }
        catch
        {
            return false;
        }
    }

    private object? CreateDynamicActionSubscriber(string channel, Type argumentType)
    {
        if (!this.EnsureLoaded() || this.getIpcSubscriberMethod is null)
        {
            return null;
        }

        try
        {
            var closedMethod = this.getIpcSubscriberMethod.MakeGenericMethod(argumentType, typeof(object));
            return closedMethod.Invoke(this.pluginInterface, [channel]);
        }
        catch
        {
            return null;
        }
    }

    private bool Failed(string message)
    {
        this.reportFailure?.Invoke(message);
        return false;
    }

    private static bool IsSubscriberAvailable(object subscriber)
        => IpcSubscriberHelper.IsInvocable(subscriber);

}
