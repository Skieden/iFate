using System;
using System.Linq;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;

namespace iFate.Services;

/// <summary>
/// Default IIpcProvider implementation that calls into IDalamudPluginInterface.GetIpcSubscriber.
/// This lives in production code and requires Dalamud at runtime.
/// </summary>
public sealed class DefaultIpcProvider : IIpcProvider
{
    private readonly IDalamudPluginInterface pluginInterface;

    public DefaultIpcProvider(IDalamudPluginInterface pluginInterface)
    {
        this.pluginInterface = pluginInterface ?? throw new ArgumentNullException(nameof(pluginInterface));
    }

    public ICallGateSubscriber<TResult>? GetSubscriber<TResult>(string label)
        => IpcSubscriberHelper.GetSubscriber<TResult>(this.pluginInterface, label);

    public ICallGateSubscriber<T1, TResult>? GetSubscriber<T1, TResult>(string label)
        => IpcSubscriberHelper.GetSubscriber<T1, TResult>(this.pluginInterface, label);

    public ICallGateSubscriber<T1, T2, TResult>? GetSubscriber<T1, T2, TResult>(string label)
        => IpcSubscriberHelper.GetSubscriber<T1, T2, TResult>(this.pluginInterface, label);

    public ICallGateSubscriber<T1, T2, T3, TResult>? GetSubscriber<T1, T2, T3, TResult>(string label)
        => IpcSubscriberHelper.GetSubscriber<T1, T2, T3, TResult>(this.pluginInterface, label);

    public ICallGateSubscriber<T1, T2, T3, T4, TResult>? GetSubscriber<T1, T2, T3, T4, TResult>(string label)
        => IpcSubscriberHelper.GetSubscriber<T1, T2, T3, T4, TResult>(this.pluginInterface, label);

    public object? GetSubscriber(string label, params Type[] genericArgs)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(label) || genericArgs is null || genericArgs.Length == 0)
            {
                return null;
            }

            // Resolve the generic IDalamudPluginInterface.GetIpcSubscriber<...>(string) overload
            // matching the requested generic arity, then bind it with the concrete signature types.
            var getIpc = typeof(IDalamudPluginInterface)
                .GetMethods()
                .Where(m => m.Name == "GetIpcSubscriber" && m.IsGenericMethodDefinition)
                .FirstOrDefault(m =>
                {
                    var parameters = m.GetParameters();
                    return parameters.Length == 1
                        && parameters[0].ParameterType == typeof(string)
                        && m.GetGenericArguments().Length == genericArgs.Length;
                });

            if (getIpc is null)
            {
                return null;
            }

            var closed = getIpc.MakeGenericMethod(genericArgs);
            return closed.Invoke(this.pluginInterface, new object[] { label });
        }
        catch
        {
            return null;
        }
    }
}
