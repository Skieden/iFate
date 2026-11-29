using System;
using Dalamud.Plugin.Ipc;

namespace Dalamud.Plugin
{
    public interface IDalamudPluginInterface
    {
        ICallGateSubscriber<TResult>? GetIpcSubscriber<TResult>(string label);
        ICallGateSubscriber<T1, TResult>? GetIpcSubscriber<T1, TResult>(string label);
        ICallGateSubscriber<T1, T2, TResult>? GetIpcSubscriber<T1, T2, TResult>(string label);
        ICallGateSubscriber<T1, T2, T3, TResult>? GetIpcSubscriber<T1, T2, T3, TResult>(string label);
        ICallGateSubscriber<T1, T2, T3, T4, TResult>? GetIpcSubscriber<T1, T2, T3, T4, TResult>(string label);

        object? GetIpcSubscriber(string label, params Type[] genericArgs);
    }
}
