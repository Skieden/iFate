using System;

namespace iFate.Services;

/// <summary>
/// Test seam for teleport operations (Telepo). Production default uses unsafe Telepo instance when available.
/// Tests can override via <see cref="OverrideTeleport"/>.
/// </summary>
public static class TelepoAdapter
{
    private static Func<int, bool>? overrideTeleport;
    private static int maxAttempts = 1;
    private static TimeSpan initialDelay = TimeSpan.Zero;
    private static IPluginLogProxy? logger;

    public static void OverrideTeleport(Func<int, bool>? func)
    {
        overrideTeleport = func;
    }

    /// <summary>
    /// Configure runtime behavior for TelepoAdapter in production. Safe to call from plugin init.
    /// </summary>
    public static void Configure(int maxAttemptsArg, TimeSpan initialDelayArg, IPluginLogProxy? log = null)
    {
        maxAttempts = Math.Max(1, maxAttemptsArg);
        initialDelay = initialDelayArg;
        logger = log;
    }

    public static bool Teleport(int aetheryteId)
    {
        try
        {
            if (overrideTeleport is not null)
            {
                return overrideTeleport(aetheryteId);
            }
            // If override provided (tests), use it first.
            if (overrideTeleport is not null)
            {
                return overrideTeleport(aetheryteId);
            }

            // If a runtime invoker was bound, attempt with retry/backoff.
            if (runtimeInvoker is null)
            {
                logger?.Information("TelepoAdapter: no runtime invoker available");
                return false;
            }

            var attempt = 0;
            var delay = initialDelay;
            while (attempt < maxAttempts)
            {
                attempt++;
                try
                {
                    var ok = runtimeInvoker.InvokeTeleport(aetheryteId);
                    if (ok) return true;
                }
                catch (Exception ex)
                {
                    logger?.Warning(ex, "TelepoAdapter: teleport attempt {0} failed", attempt);
                }

                if (attempt < maxAttempts && delay > TimeSpan.Zero)
                {
                    try { System.Threading.Thread.Sleep(delay); } catch { }
                    // exponential backoff
                    delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, TimeSpan.FromSeconds(5).Ticks));
                }
            }

            logger?.Information("TelepoAdapter: all attempts failed");
            return false;
        }
        catch
        {
            return false;
        }
    }

    // Runtime invoker bound via reflection when running inside the plugin host.
    private sealed class RuntimeInvoker
    {
        private readonly object instance;
        private readonly System.Reflection.MethodInfo? updateListMethod;
        private readonly System.Reflection.MethodInfo? teleportMethod;

        public RuntimeInvoker(object instance, System.Reflection.MethodInfo? updateListMethod, System.Reflection.MethodInfo? teleportMethod)
        {
            this.instance = instance;
            this.updateListMethod = updateListMethod;
            this.teleportMethod = teleportMethod;
        }

        public bool InvokeTeleport(int aetheryteId)
        {
            try
            {
                if (this.updateListMethod is not null)
                {
                    this.updateListMethod.Invoke(this.instance, Array.Empty<object>());
                }

                if (this.teleportMethod is null) return false;
                var ret = this.teleportMethod.Invoke(this.instance, new object[] { (uint)aetheryteId, 0 });
                if (ret is bool b) return b;
                if (ret is int i) return i != 0;
                return false;
            }
            catch
            {
                return false;
            }
        }
    }

    private static RuntimeInvoker? runtimeInvoker;

    /// <summary>
    /// Attempt to bind to the runtime Telepo type via reflection. Safe to call in any environment.
    /// </summary>
    public static void BindToRuntime()
    {
        try
        {
            var tpType = Type.GetType("FFXIVClientStructs.FFXIV.Client.Game.UI.Telepo, FFXIVClientStructs");
            if (tpType is null) return;

            object? inst = null;
            var prop = tpType.GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (prop != null)
            {
                inst = prop.GetValue(null);
            }
            else
            {
                var mi = tpType.GetMethod("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (mi != null) inst = mi.Invoke(null, Array.Empty<object>());
            }

            if (inst is null) return;

            var update = tpType.GetMethod("UpdateAetheryteList", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var tele = tpType.GetMethod("Teleport", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

            runtimeInvoker = new RuntimeInvoker(inst, update, tele);
            logger?.Information("TelepoAdapter: runtime invoker bound to Telepo");
        }
        catch
        {
            // ignore - binding is best-effort
        }
    }
}
