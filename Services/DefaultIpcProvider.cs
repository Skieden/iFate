using System;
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
        // Attempt to forward request to the typed helpers based on genericArgs length.
        try
        {
            switch (genericArgs?.Length)
            {
                case 1:
                    return IpcSubscriberHelper.GetSubscriber<object>(this.pluginInterface, label);
                case 2:
                    return IpcSubscriberHelper.GetSubscriber<object, object>(this.pluginInterface, label);
                case 3:
                    return IpcSubscriberHelper.GetSubscriber<object, object, object>(this.pluginInterface, label);
                case 4:
                    return IpcSubscriberHelper.GetSubscriber<object, object, object, object>(this.pluginInterface, label);
                case 5:
                    return IpcSubscriberHelper.GetSubscriber<object, object, object, object, object>(this.pluginInterface, label);
                default:
                    return null;
            }
        }
        catch
        {
            return null;
        }
    }
}
