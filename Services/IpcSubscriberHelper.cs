using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using System;

namespace iFate.Services;

/// <summary>
/// A standardized helper for managing Dalamud IPC subscribers defensively.
/// Handles availability checks, versioning (if applicable), and consistent error handling.
/// </summary>
public static class IpcSubscriberHelper
{
    public static ICallGateSubscriber<TResult>? GetSubscriber<TResult>(IDalamudPluginInterface pi, string label)
    {
        try
        {
            var subscriber = pi.GetIpcSubscriber<TResult>(label);
            return subscriber;
        }
        catch
        {
            return null;
        }
    }

    public static ICallGateSubscriber<T1, TResult>? GetSubscriber<T1, TResult>(IDalamudPluginInterface pi, string label)
    {
        try
        {
            return pi.GetIpcSubscriber<T1, TResult>(label);
        }
        catch
        {
            return null;
        }
    }

    public static ICallGateSubscriber<T1, T2, TResult>? GetSubscriber<T1, T2, TResult>(IDalamudPluginInterface pi, string label)
    {
        try
        {
            return pi.GetIpcSubscriber<T1, T2, TResult>(label);
        }
        catch
        {
            return null;
        }
    }

    public static ICallGateSubscriber<T1, T2, T3, TResult>? GetSubscriber<T1, T2, T3, TResult>(IDalamudPluginInterface pi, string label)
    {
        try
        {
            return pi.GetIpcSubscriber<T1, T2, T3, TResult>(label);
        }
        catch
        {
            return null;
        }
    }

    public static ICallGateSubscriber<T1, T2, T3, T4, TResult>? GetSubscriber<T1, T2, T3, T4, TResult>(IDalamudPluginInterface pi, string label)
    {
        try
        {
            return pi.GetIpcSubscriber<T1, T2, T3, T4, TResult>(label);
        }
        catch
        {
            return null;
        }
    }

    public static bool TryInvoke<TResult>(ICallGateSubscriber<TResult>? subscriber, out TResult result)
    {
        if (subscriber is { HasFunction: true })
        {
            try
            {
                result = subscriber.InvokeFunc();
                return true;
            }
            catch { }
        }
        result = default!;
        return false;
    }

    public static bool TryInvokeAction(ICallGateSubscriber<object>? subscriber)
    {
        if (subscriber is { HasFunction: true })
        {
            try
            {
                subscriber.InvokeAction();
                return true;
            }
            catch { }
        }
        return false;
    }

    public static bool TryInvokeAction<T1>(ICallGateSubscriber<T1, object>? subscriber, T1 arg1)
    {
        if (subscriber is { HasFunction: true })
        {
            try
            {
                subscriber.InvokeAction(arg1);
                return true;
            }
            catch { }
        }
        return false;
    }

    public static bool TryInvokeAction<T1, T2>(ICallGateSubscriber<T1, T2, object>? subscriber, T1 arg1, T2 arg2)
    {
        if (subscriber is { HasFunction: true })
        {
            try
            {
                subscriber.InvokeAction(arg1, arg2);
                return true;
            }
            catch { }
        }
        return false;
    }

    public static bool TryInvoke<T1, TResult>(ICallGateSubscriber<T1, TResult>? subscriber, out TResult result, T1 arg1)
    {
        if (subscriber is { HasFunction: true })
        {
            try
            {
                result = subscriber.InvokeFunc(arg1);
                return true;
            }
            catch { }
        }
        result = default!;
        return false;
    }

    public static bool TryInvoke<T1, T2, TResult>(ICallGateSubscriber<T1, T2, TResult>? subscriber, out TResult result, T1 arg1, T2 arg2)
    {
        if (subscriber is { HasFunction: true })
        {
            try
            {
                result = subscriber.InvokeFunc(arg1, arg2);
                return true;
            }
            catch { }
        }
        result = default!;
        return false;
    }

    public static bool TryInvoke<T1, T2, T3, TResult>(ICallGateSubscriber<T1, T2, T3, TResult>? subscriber, out TResult result, T1 arg1, T2 arg2, T3 arg3)
    {
        if (subscriber is { HasFunction: true })
        {
            try
            {
                result = subscriber.InvokeFunc(arg1, arg2, arg3);
                return true;
            }
            catch { }
        }
        result = default!;
        return false;
    }

    public static bool TryInvoke<T1, T2, T3, T4, TResult>(ICallGateSubscriber<T1, T2, T3, T4, TResult>? subscriber, out TResult result, T1 arg1, T2 arg2, T3 arg3, T4 arg4)
    {
        if (subscriber is { HasFunction: true })
        {
            try
            {
                result = subscriber.InvokeFunc(arg1, arg2, arg3, arg4);
                return true;
            }
            catch { }
        }
        result = default!;
        return false;
    }
}
