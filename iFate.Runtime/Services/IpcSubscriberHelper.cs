using System;
using System.Reflection;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;

namespace iFate.Services;

/// <summary>
/// A standardized helper for managing Dalamud IPC subscribers defensively.
/// Handles availability checks, versioning (if applicable), and consistent error handling.
/// </summary>
public static class IpcSubscriberHelper
{
    // Overloads that accept IIpcProvider to support test seams and decoupling from Dalamud at call sites.

    // Overloads that accept IIpcProvider returning raw subscriber objects and casting to expected types.
    public static ICallGateSubscriber<TResult>? GetSubscriber<TResult>(IIpcProvider? provider, string label)
    {
        try
        {
            var obj = provider?.GetSubscriber(label, typeof(TResult));
            return obj as ICallGateSubscriber<TResult>;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.GetSubscriber failed for '{0}': {1}", label, ex.Message);
            return null;
        }
    }

    public static ICallGateSubscriber<T1, TResult>? GetSubscriber<T1, TResult>(IIpcProvider? provider, string label)
    {
        try
        {
            var obj = provider?.GetSubscriber(label, typeof(T1), typeof(TResult));
            return obj as ICallGateSubscriber<T1, TResult>;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.GetSubscriber failed for '{0}': {1}", label, ex.Message);
            return null;
        }
    }

    public static ICallGateSubscriber<T1, T2, TResult>? GetSubscriber<T1, T2, TResult>(IIpcProvider? provider, string label)
    {
        try
        {
            var obj = provider?.GetSubscriber(label, typeof(T1), typeof(T2), typeof(TResult));
            return obj as ICallGateSubscriber<T1, T2, TResult>;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.GetSubscriber failed for '{0}': {1}", label, ex.Message);
            return null;
        }
    }

    public static ICallGateSubscriber<T1, T2, T3, TResult>? GetSubscriber<T1, T2, T3, TResult>(IIpcProvider? provider, string label)
    {
        try
        {
            var obj = provider?.GetSubscriber(label, typeof(T1), typeof(T2), typeof(T3), typeof(TResult));
            return obj as ICallGateSubscriber<T1, T2, T3, TResult>;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.GetSubscriber failed for '{0}': {1}", label, ex.Message);
            return null;
        }
    }

    public static ICallGateSubscriber<T1, T2, T3, T4, TResult>? GetSubscriber<T1, T2, T3, T4, TResult>(IIpcProvider? provider, string label)
    {
        try
        {
            var obj = provider?.GetSubscriber(label, typeof(T1), typeof(T2), typeof(T3), typeof(T4), typeof(TResult));
            return obj as ICallGateSubscriber<T1, T2, T3, T4, TResult>;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.GetSubscriber failed for '{0}': {1}", label, ex.Message);
            return null;
        }
    }

    public static ICallGateSubscriber<TResult>? GetSubscriber<TResult>(IDalamudPluginInterface pi, string label)
    {
        try
        {
            var subscriber = pi.GetIpcSubscriber<TResult>(label);
            return subscriber;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.GetSubscriber failed for '{0}': {1}", label, ex.Message);
            return null;
        }
    }

    public static ICallGateSubscriber<T1, TResult>? GetSubscriber<T1, TResult>(IDalamudPluginInterface pi, string label)
    {
        try
        {
            return pi.GetIpcSubscriber<T1, TResult>(label);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.GetSubscriber failed for '{0}': {1}", label, ex.Message);
            return null;
        }
    }

    public static ICallGateSubscriber<T1, T2, TResult>? GetSubscriber<T1, T2, TResult>(IDalamudPluginInterface pi, string label)
    {
        try
        {
            return pi.GetIpcSubscriber<T1, T2, TResult>(label);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.GetSubscriber failed for '{0}': {1}", label, ex.Message);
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
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.TryInvoke failed: {0}", ex.Message);
            }
        }
        result = default!;
        return false;
    }

    public static bool TryInvokeAction(ICallGateSubscriber<object>? subscriber)
    {
        if (subscriber is { HasAction: true })
        {
            try
            {
                subscriber.InvokeAction();
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.TryInvokeAction failed: {0}", ex.Message);
            }
        }
        return false;
    }

    public static bool TryInvokeAction<T1>(ICallGateSubscriber<T1, object>? subscriber, T1 arg1)
    {
        if (subscriber is { HasAction: true })
        {
            try
            {
                subscriber.InvokeAction(arg1);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.TryInvokeAction failed: {0}", ex.Message);
            }
        }
        return false;
    }

    public static bool TryInvokeAction<T1, T2>(ICallGateSubscriber<T1, T2, object>? subscriber, T1 arg1, T2 arg2)
    {
        if (subscriber is { HasAction: true })
        {
            try
            {
                subscriber.InvokeAction(arg1, arg2);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.TryInvokeAction failed: {0}", ex.Message);
            }
        }
        return false;
    }

    /// <summary>
    /// Reflection-based availability check that works on any subscriber object regardless of concrete type.
    /// Returns true if the subscriber has either HasAction=true or HasFunction=true.
    /// Falls back to true when the subscriber type exposes neither property (older Dalamud builds).
    /// </summary>
    public static bool IsInvocable(object? subscriber)
    {
        try { return IsInvocableCore(subscriber); }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("IPC availability check failed: {0}", ex.Message);
            return false;
        }
    }

    private static bool IsInvocableCore(object? subscriber)
    {
        if (subscriber is null)
        {
            return false;
        }

        var subscriberType = subscriber.GetType();
        var hasAnyFlag = false;

        var hasActionProp = subscriberType.GetProperty("HasAction");
        if (hasActionProp?.PropertyType == typeof(bool))
        {
            hasAnyFlag = true;
            if ((bool)(hasActionProp.GetValue(subscriber) ?? false))
            {
                return true;
            }
        }

        var hasFunctionProp = subscriberType.GetProperty("HasFunction");
        if (hasFunctionProp?.PropertyType == typeof(bool))
        {
            hasAnyFlag = true;
            if ((bool)(hasFunctionProp.GetValue(subscriber) ?? false))
            {
                return true;
            }
        }

        return !hasAnyFlag;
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
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.TryInvoke failed: {0}", ex.Message);
            }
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
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.TryInvoke failed: {0}", ex.Message);
            }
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
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.TryInvoke failed: {0}", ex.Message);
            }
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

    // Generic object-based invoker to support test doubles that do not reference Dalamud IPC interfaces.
    public static bool TryInvokeObject<TResult>(object? subscriber, out TResult result, params object?[] args)
    {
        result = default!;
        if (subscriber is null) return false;

        try
        {
            var type = subscriber.GetType();
            var hasFunctionProp = type.GetProperty("HasFunction");
            if (hasFunctionProp != null)
            {
                var hasFunction = hasFunctionProp.GetValue(subscriber) as bool? ?? false;
                if (!hasFunction) return false;
            }

            // Find InvokeFunc method with matching parameter count and argument types.
            var methods = type.GetMethods();
            MethodInfo? matchedMethod = null;
            foreach (var candidate in methods)
            {
                if (!candidate.Name.Equals("InvokeFunc", StringComparison.Ordinal))
                {
                    continue;
                }

                var parameters = candidate.GetParameters();
                if (parameters.Length != args.Length)
                {
                    continue;
                }

                var matches = true;
                for (var i = 0; i < parameters.Length; i++)
                {
                    var arg = args[i];
                    var parameterType = parameters[i].ParameterType;
                    if (arg is null)
                    {
                        if (parameterType.IsValueType && Nullable.GetUnderlyingType(parameterType) is null)
                        {
                            matches = false;
                            break;
                        }

                        continue;
                    }

                    if (!parameterType.IsInstanceOfType(arg))
                    {
                        matches = false;
                        break;
                    }
                }

                if (!matches)
                {
                    continue;
                }

                matchedMethod = candidate;
                break;
            }

            if (matchedMethod is null)
            {
                return false;
            }

            var ret = matchedMethod.Invoke(subscriber, args);
            if (ret is TResult typed)
            {
                result = typed;
                return true;
            }

            if (ret is null)
            {
                return !typeof(TResult).IsValueType || Nullable.GetUnderlyingType(typeof(TResult)) is not null;
            }

            var targetType = typeof(TResult);
            var underlyingType = Nullable.GetUnderlyingType(targetType) ?? targetType;
            if (underlyingType.IsAssignableFrom(ret.GetType()))
            {
                result = (TResult)ret;
                return true;
            }

            result = (TResult)Convert.ChangeType(ret, underlyingType);
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.TryInvokeObject failed: {0}", ex.Message);
        }

        return false;
    }

    public static bool TryInvokeActionObject(object? subscriber, params object?[] args)
    {
        if (subscriber is null) return false;
        try
        {
            var type = subscriber.GetType();
            var hasActionProp = type.GetProperty("HasAction");
            var hasAction = false;
            if (hasActionProp != null)
            {
                hasAction = hasActionProp.GetValue(subscriber) as bool? ?? false;
            }

            var methods = type.GetMethods();
            MethodInfo? actionMethod = null;
            if (hasAction)
            {
                foreach (var candidate in methods)
                {
                    if (!candidate.Name.Equals("InvokeAction", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var parameters = candidate.GetParameters();
                    if (parameters.Length != args.Length)
                    {
                        continue;
                    }

                    var matches = true;
                    for (var i = 0; i < parameters.Length; i++)
                    {
                        var arg = args[i];
                        if (arg is null)
                        {
                            var parameterType = parameters[i].ParameterType;
                            if (parameterType.IsValueType && Nullable.GetUnderlyingType(parameterType) is null)
                            {
                                matches = false;
                                break;
                            }

                            continue;
                        }

                        if (!parameters[i].ParameterType.IsInstanceOfType(arg))
                        {
                            matches = false;
                            break;
                        }
                    }

                    if (matches)
                    {
                        actionMethod = candidate;
                        break;
                    }
                }
            }

            if (actionMethod is not null)
            {
                actionMethod.Invoke(subscriber, args);
                return true;
            }

            // Fallback: many IPC callgates are function-only even for command-style verbs.
            // Preserve a command function's explicit rejection.
            var hasFunctionProperty = type.GetProperty("HasFunction");
            if (hasFunctionProperty is not null && hasFunctionProperty.GetValue(subscriber) is not true) return false;
            foreach (var mm in methods)
            {
                if (!mm.Name.Equals("InvokeFunc", StringComparison.Ordinal))
                {
                    continue;
                }

                var ps = mm.GetParameters();
                if (ps.Length != args.Length)
                {
                    continue;
                }

                var matches = true;
                for (var i = 0; i < ps.Length; i++)
                {
                    var arg = args[i];
                    var parameterType = ps[i].ParameterType;
                    if (arg is null)
                    {
                        if (parameterType.IsValueType && Nullable.GetUnderlyingType(parameterType) is null)
                        {
                            matches = false;
                            break;
                        }

                        continue;
                    }

                    if (!parameterType.IsInstanceOfType(arg))
                    {
                        matches = false;
                        break;
                    }
                }

                if (!matches)
                {
                    continue;
                }

                var result = mm.Invoke(subscriber, args);
                return result is not bool accepted || accepted;
            }

            return false;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("IpcSubscriberHelper.TryInvokeActionObject failed: {0}", ex.Message);
        }
        return false;
    }
}
