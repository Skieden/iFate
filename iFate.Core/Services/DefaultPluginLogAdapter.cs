using System;
using System.Reflection;

namespace iFate.Services;

public sealed class DefaultPluginLogAdapter : IPluginLogProxy
{
    private readonly object? inner;
    private readonly MethodInfo? infoMethod;
    private readonly MethodInfo? warnMethod1; // Warning(string, params)
    private readonly MethodInfo? warnMethod2; // Warning(Exception, string, params)

    public DefaultPluginLogAdapter(object? inner)
    {
        this.inner = inner;
        if (inner is not null)
        {
            var t = inner.GetType();
            this.infoMethod = t.GetMethod("Information", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(string), typeof(object[]) }, null);
            this.warnMethod1 = t.GetMethod("Warning", BindingFlags.Public | BindingFlags.Instance, null, new Type[] { typeof(string), typeof(object[]) }, null);
            this.warnMethod2 = t.GetMethod("Warning", BindingFlags.Public | BindingFlags.Instance, null, new Type[] { typeof(Exception), typeof(string), typeof(object[]) }, null);
        }
    }

    public void Information(string message, params object[] args)
    {
        try { this.infoMethod?.Invoke(this.inner, new object[] { message, args }); } catch { }
    }

    public void Warning(Exception? ex, string message, params object[] args)
    {
        try
        {
            if (ex is null)
            {
                this.warnMethod1?.Invoke(this.inner, new object[] { message, args });
            }
            else
            {
                this.warnMethod2?.Invoke(this.inner, new object[] { ex, message, args });
            }
        }
        catch { }
    }

    public void Warning(string message, params object[] args)
    {
        try { this.warnMethod1?.Invoke(this.inner, new object[] { message, args }); } catch { }
    }
}
