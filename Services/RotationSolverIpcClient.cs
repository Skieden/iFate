using System.Reflection;
using Dalamud.Plugin;

namespace iFate.Services;

internal sealed class RotationSolverIpcClient
{
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly object syncRoot = new();
    private Type? stateCommandType;
    private MethodInfo? getIpcSubscriberMethod;
    private bool initialized;

    public RotationSolverIpcClient(IDalamudPluginInterface pluginInterface)
    {
        this.pluginInterface = pluginInterface;
    }

    public bool IsAvailable()
        => this.HasActionSubscriber<string>("RotationSolverReborn.Test")
            || this.SupportsModeSwitching();

    public bool SupportsModeSwitching()
        => this.EnsureLoaded()
            && this.stateCommandType is not null
            && this.HasDynamicActionSubscriber("RotationSolverReborn.ChangeOperatingMode", this.stateCommandType);

    public bool TrySetAutoMode()
        => this.TrySetOperatingMode("Auto");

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
            if (this.initialized)
            {
                return this.stateCommandType is not null && this.getIpcSubscriberMethod is not null;
            }

            var basicAssembly = AppDomain.CurrentDomain
                .GetAssemblies()
                .FirstOrDefault(candidate => string.Equals(candidate.GetName().Name, "RotationSolver.Basic", StringComparison.OrdinalIgnoreCase));
            if (basicAssembly is null)
            {
                var basicPath = ResolveBasicPath();
                if (!string.IsNullOrWhiteSpace(basicPath) && File.Exists(basicPath))
                {
                    try
                    {
                        basicAssembly = Assembly.LoadFrom(basicPath);
                    }
                    catch
                    {
                        basicAssembly = null;
                    }
                }
            }

            this.stateCommandType = basicAssembly?.GetType("RotationSolver.Basic.Data.StateCommandType", throwOnError: false);
            this.getIpcSubscriberMethod = typeof(IDalamudPluginInterface)
                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(method => method.Name == "GetIpcSubscriber"
                    && method.IsGenericMethodDefinition
                    && method.GetGenericArguments().Length == 2
                    && method.GetParameters() is var parameters
                    && parameters.Length == 1
                    && parameters[0].ParameterType == typeof(string));
            this.initialized = true;
            return this.stateCommandType is not null && this.getIpcSubscriberMethod is not null;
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
                return false;
            }

            var invokeMethod = subscriber.GetType().GetMethod("InvokeAction", [argumentType]);
            if (invokeMethod is null)
            {
                return false;
            }

            try
            {
                _ = invokeMethod.Invoke(subscriber, [argument]);
                try { IpcTelemetry.Append(channel, new object[] { argument }, null, true); } catch { }
                return true;
            }
            catch
            {
                try { IpcTelemetry.Append(channel, new object[] { argument }, null, false); } catch { }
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

    private static bool IsSubscriberAvailable(object subscriber)
    {
        var subscriberType = subscriber.GetType();

        var hasAnyAvailabilityFlag = false;
        var hasAction = subscriberType.GetProperty("HasAction");
        if (hasAction?.PropertyType == typeof(bool))
        {
            hasAnyAvailabilityFlag = true;
            if ((bool)(hasAction.GetValue(subscriber) ?? false))
            {
                return true;
            }
        }

        var hasFunction = subscriberType.GetProperty("HasFunction");
        if (hasFunction?.PropertyType == typeof(bool))
        {
            hasAnyAvailabilityFlag = true;
            if ((bool)(hasFunction.GetValue(subscriber) ?? false))
            {
                return true;
            }
        }

        return !hasAnyAvailabilityFlag;
    }

    private static string? ResolveBasicPath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(appData))
        {
            return null;
        }

        var installedPluginsRoot = Path.Combine(appData, "XIVLauncher", "installedPlugins");
        if (!Directory.Exists(installedPluginsRoot))
        {
            return null;
        }

        return EnumerateCandidatePaths(installedPluginsRoot)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(IsDirectRotationSolverPath)
            .ThenByDescending(GetVersionFromPath)
            .FirstOrDefault();
    }

    private static IEnumerable<string> EnumerateCandidatePaths(string installedPluginsRoot)
    {
        var directRoot = Path.Combine(installedPluginsRoot, "RotationSolver");
        if (Directory.Exists(directRoot))
        {
            foreach (var versionDirectory in Directory.EnumerateDirectories(directRoot))
            {
                var basicPath = Path.Combine(versionDirectory, "RotationSolver.Basic.dll");
                if (File.Exists(basicPath))
                {
                    yield return basicPath;
                }
            }
        }

        foreach (var basicPath in Directory.EnumerateFiles(installedPluginsRoot, "RotationSolver.Basic.dll", SearchOption.AllDirectories))
        {
            yield return basicPath;
        }
    }

    private static bool IsDirectRotationSolverPath(string path)
        => path.Contains($"{Path.DirectorySeparatorChar}RotationSolver{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);

    private static Version GetVersionFromPath(string path)
    {
        var directoryName = Path.GetFileName(Path.GetDirectoryName(path));
        return Version.TryParse(directoryName, out var version)
            ? version
            : new Version(0, 0);
    }
}