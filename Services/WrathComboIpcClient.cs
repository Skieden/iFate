using System.Reflection;
using Dalamud.Plugin;

namespace iFate.Services;

internal sealed class WrathComboIpcClient
{
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly object syncRoot = new();
    private Type? wrapperType;
    private Type? configOptionType;
    private Type? errorTypeType;
    private MethodInfo? initWithPluginInterfaceMethod;
    private MethodInfo? initWithoutPluginInterfaceMethod;
    private MethodInfo? ipcReadyMethod;
    private MethodInfo? registerForLeaseMethod;
    private MethodInfo? releaseControlMethod;
    private MethodInfo? getAutoRotationStateMethod;
    private MethodInfo? isCurrentJobAutoRotationReadyMethod;
    private MethodInfo? setAutoRotationStateMethod;
    private MethodInfo? setCurrentJobAutoRotationReadyMethod;
    private MethodInfo? setAutoRotationConfigStateBoolMethod;
    private bool initialized;

    public WrathComboIpcClient(IDalamudPluginInterface pluginInterface)
    {
        this.pluginInterface = pluginInterface;
    }

    public bool IsAvailable()
        => this.TryInvokeBool(this.ipcReadyMethod, out var ready) && ready;

    public bool SupportsLeaseControl()
        => this.EnsureLoaded()
            && this.registerForLeaseMethod is not null
            && this.releaseControlMethod is not null;

    public bool SupportsAutoRotationStateControl()
        => this.EnsureLoaded()
            && this.getAutoRotationStateMethod is not null
            && this.setAutoRotationStateMethod is not null;

    public bool SupportsJobReadinessControl()
        => this.EnsureLoaded()
            && this.isCurrentJobAutoRotationReadyMethod is not null
            && this.setCurrentJobAutoRotationReadyMethod is not null;

    public bool TryRegisterForLease(out Guid lease)
    {
        lease = Guid.Empty;
        var invoked = this.TryInvoke(this.registerForLeaseMethod, out var result, "iFate", "iFate");
        try { IpcTelemetry.Append("WrathCombo.RegisterForLease", new object[] { "iFate", "iFate" }, result, invoked && result is Guid); } catch { }
        if (!invoked)
        {
            lease = Guid.Empty;
            return false;
        }

        if (result is Guid guid)
        {
            lease = guid;
            return true;
        }

        lease = Guid.Empty;
        return false;
    }

    public bool TryReleaseControl(Guid lease)
    {
        if (lease == Guid.Empty) return false;
        var ok = this.TryInvoke(this.releaseControlMethod, out var r, lease);
        try { IpcTelemetry.Append("WrathCombo.ReleaseControl", new object[] { lease }, r, ok && r is not null); } catch { }
        return ok;
    }

    public bool TryGetAutoRotationState(out bool enabled)
    {
        var ok = this.TryInvokeBool(this.getAutoRotationStateMethod, out enabled);
        try { IpcTelemetry.Append("WrathCombo.GetAutoRotationState", Array.Empty<object>(), enabled, ok); } catch { }
        return ok;
    }

    public bool TryIsCurrentJobAutoRotationReady(out bool ready)
    {
        var ok = this.TryInvokeBool(this.isCurrentJobAutoRotationReadyMethod, out ready);
        try { IpcTelemetry.Append("WrathCombo.IsCurrentJobAutoRotationReady", Array.Empty<object>(), ready, ok); } catch { }
        return ok;
    }

    public bool TrySetAutoRotationState(Guid lease, bool enabled)
    {
        var ok = this.TryInvokeSetResult(this.setAutoRotationStateMethod, lease, enabled);
        try { IpcTelemetry.Append("WrathCombo.SetAutoRotationState", new object[] { lease, enabled }, ok ? "Okay" : null, ok); } catch { }
        return ok;
    }

    public bool TrySetCurrentJobAutoRotationReady(Guid lease)
    {
        var ok = this.TryInvokeSetResult(this.setCurrentJobAutoRotationReadyMethod, lease);
        try { IpcTelemetry.Append("WrathCombo.SetCurrentJobAutoRotationReady", new object[] { lease }, ok ? "Okay" : null, ok); } catch { }
        return ok;
    }

    public bool TrySetConfigBool(Guid lease, string optionName, bool value)
    {
        if (!this.EnsureLoaded() || this.configOptionType is null || this.setAutoRotationConfigStateBoolMethod is null)
        {
            return false;
        }

        try
        {
            var parsedOption = Enum.Parse(this.configOptionType, optionName, ignoreCase: true);
            var ok = this.TryInvokeSetResult(this.setAutoRotationConfigStateBoolMethod, lease, parsedOption, value);
            try { IpcTelemetry.Append($"WrathCombo.SetConfig.{optionName}", new object[] { lease, value }, ok ? "Okay" : null, ok); } catch { }
            return ok;
        }
        catch
        {
            try { IpcTelemetry.Append($"WrathCombo.SetConfig.{optionName}", new object[] { lease, value }, null, false); } catch { }
            return false;
        }
    }

    private bool EnsureLoaded()
    {
        lock (this.syncRoot)
        {
            if (this.wrapperType is null)
            {
                var assembly = AppDomain.CurrentDomain
                    .GetAssemblies()
                    .FirstOrDefault(candidate => string.Equals(candidate.GetName().Name, "WrathCombo.API", StringComparison.OrdinalIgnoreCase));
                if (assembly is null)
                {
                    var apiPath = ResolveApiPath();
                    if (string.IsNullOrWhiteSpace(apiPath) || !File.Exists(apiPath))
                    {
                        return false;
                    }

                    try
                    {
                        assembly = Assembly.LoadFrom(apiPath);
                    }
                    catch
                    {
                        return false;
                    }
                }

                this.wrapperType = assembly.GetType("WrathCombo.API.WrathIPCWrapper", throwOnError: false);
                this.configOptionType = assembly.GetType("WrathCombo.API.Enum.AutoRotationConfigOption", throwOnError: false);
                this.errorTypeType = assembly.GetType("WrathCombo.API.WrathIPCWrapper+ErrorType", throwOnError: false);
                if (this.wrapperType is null || this.configOptionType is null)
                {
                    return false;
                }

                var methods = this.wrapperType.GetMethods(BindingFlags.Public | BindingFlags.Static);
                this.initWithPluginInterfaceMethod = methods.FirstOrDefault(method => method.Name == "Init"
                    && method.GetParameters() is var parameters
                    && parameters.Length == 2
                    && typeof(IDalamudPluginInterface).IsAssignableFrom(parameters[0].ParameterType));
                this.initWithoutPluginInterfaceMethod = methods.FirstOrDefault(method => method.Name == "Init"
                    && method.GetParameters().Length == 1);
                this.ipcReadyMethod = methods.FirstOrDefault(method => method.Name == "IPCReady" && method.GetParameters().Length == 0);
                this.registerForLeaseMethod = methods.FirstOrDefault(method => method.Name == "RegisterForLease" && method.GetParameters().Length == 2);
                this.releaseControlMethod = methods.FirstOrDefault(method => method.Name == "ReleaseControl" && method.GetParameters().Length == 1);
                this.getAutoRotationStateMethod = methods.FirstOrDefault(method => method.Name == "GetAutoRotationState" && method.GetParameters().Length == 0);
                this.isCurrentJobAutoRotationReadyMethod = methods.FirstOrDefault(method => method.Name == "IsCurrentJobAutoRotationReady" && method.GetParameters().Length == 0);
                this.setAutoRotationStateMethod = methods.FirstOrDefault(method => method.Name == "SetAutoRotationState"
                    && method.GetParameters() is var parameters
                    && parameters.Length == 2
                    && parameters[0].ParameterType == typeof(Guid)
                    && parameters[1].ParameterType == typeof(bool));
                this.setCurrentJobAutoRotationReadyMethod = methods.FirstOrDefault(method => method.Name == "SetCurrentJobAutoRotationReady"
                    && method.GetParameters().Length == 1
                    && method.GetParameters()[0].ParameterType == typeof(Guid));
                this.setAutoRotationConfigStateBoolMethod = methods.FirstOrDefault(method => method.Name == "SetAutoRotationConfigState"
                    && method.GetParameters() is var parameters
                    && parameters.Length == 3
                    && parameters[0].ParameterType == typeof(Guid)
                    && parameters[2].ParameterType == typeof(bool));
            }

            if (this.initialized)
            {
                return true;
            }

            var errorValue = this.GetErrorTypeValue("None");
            try
            {
                if (this.initWithPluginInterfaceMethod is not null && errorValue is not null)
                {
                    this.initWithPluginInterfaceMethod.Invoke(null, [this.pluginInterface, errorValue]);
                }
                else if (this.initWithoutPluginInterfaceMethod is not null && errorValue is not null)
                {
                    this.initWithoutPluginInterfaceMethod.Invoke(null, [errorValue]);
                }
                else
                {
                    return false;
                }

                this.initialized = true;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    private object? GetErrorTypeValue(string memberName)
    {
        if (this.errorTypeType is null)
        {
            return null;
        }

        try
        {
            return Enum.Parse(this.errorTypeType, memberName, ignoreCase: true);
        }
        catch
        {
            return Activator.CreateInstance(this.errorTypeType);
        }
    }

    private bool TryInvokeBool(MethodInfo? method, out bool value, params object?[] arguments)
    {
        value = false;
        if (!this.TryInvoke(method, out var result, arguments) || result is not bool boolResult)
        {
            return false;
        }

        value = boolResult;
        return true;
    }

    private bool TryInvokeSetResult(MethodInfo? method, params object?[] arguments)
    {
        if (!this.TryInvoke(method, out var result, arguments) || result is null)
        {
            return false;
        }

        var label = result.ToString();
        return !string.IsNullOrWhiteSpace(label)
            && (label.StartsWith("Okay", StringComparison.OrdinalIgnoreCase)
                || string.Equals(label, "IGNORED", StringComparison.OrdinalIgnoreCase)
                || string.Equals(label, "Duplicate", StringComparison.OrdinalIgnoreCase));
    }

    private bool TryInvoke(MethodInfo? method, out object? result, params object?[] arguments)
    {
        result = null;
        if (!this.EnsureLoaded() || method is null)
        {
            return false;
        }

        try
        {
            result = method.Invoke(null, arguments);
            try { IpcTelemetry.Append(method.Name, arguments, result, true); } catch { }
            return true;
        }
        catch
        {
            try { IpcTelemetry.Append(method?.Name ?? "WrathCombo", arguments, null, false); } catch { }
            result = null;
            return false;
        }
    }

    private static string? ResolveApiPath()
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
            .OrderByDescending(IsDirectWrathPath)
            .ThenByDescending(GetVersionFromPath)
            .FirstOrDefault();
    }

    private static IEnumerable<string> EnumerateCandidatePaths(string installedPluginsRoot)
    {
        var directWrathRoot = Path.Combine(installedPluginsRoot, "WrathCombo");
        if (Directory.Exists(directWrathRoot))
        {
            foreach (var versionDirectory in Directory.EnumerateDirectories(directWrathRoot))
            {
                var apiPath = Path.Combine(versionDirectory, "WrathCombo.API.dll");
                if (File.Exists(apiPath))
                {
                    yield return apiPath;
                }
            }
        }

        foreach (var apiPath in Directory.EnumerateFiles(installedPluginsRoot, "WrathCombo.API.dll", SearchOption.AllDirectories))
        {
            yield return apiPath;
        }
    }

    private static bool IsDirectWrathPath(string path)
        => path.Contains($"{Path.DirectorySeparatorChar}WrathCombo{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);

    private static Version GetVersionFromPath(string path)
    {
        var directoryName = Path.GetFileName(Path.GetDirectoryName(path));
        return Version.TryParse(directoryName, out var version)
            ? version
            : new Version(0, 0);
    }
}