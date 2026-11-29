using System.Collections.Concurrent;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Newtonsoft.Json.Linq;
namespace iFate.Services;

internal sealed record TimelineLogEvent(string[] Fields, string Raw, string? Legacy, DateTime ReceivedUtc);
/// <summary>IINACT's public Overlay IPC. The worker callback only queues bounded snapshots.</summary>
internal sealed class TimelineLogFeed : IDisposable
{
    private readonly IDalamudPluginInterface pi;
    private int providerDirty = 1;
    public TimelineLogFeed(IDalamudPluginInterface pi)
    {
        this.pi = pi;
        pi.ActivePluginsChanged += this.OnPluginsChanged;
    }
    private void OnPluginsChanged(IActivePluginsChangedEventArgs _) => Interlocked.Exchange(ref this.providerDirty, 1);
    private readonly string name = "iFate.Timeline." + Guid.NewGuid().ToString("N");
    private readonly ConcurrentQueue<TimelineLogEvent> queue = new();
    private ICallGateProvider<JObject, bool>? output;
    private bool connected;
    private int queued;
    private int disposed;
    public string Status { get; private set; } = "Not connected";
    public void Connect()
    {
        if (Volatile.Read(ref disposed) != 0) return;
        var changed = Interlocked.Exchange(ref this.providerDirty, 0) != 0;
        if (!changed) return;
        if (connected) this.Disconnect();
        Interlocked.Exchange(ref this.providerDirty, 0);
        try
        {
            output ??= pi.GetIpcProvider<JObject, bool>(name);
            output.RegisterFunc(OnData);
            if (!pi.GetIpcSubscriber<string, bool>("IINACT.CreateSubscriber").InvokeFunc(name))
            { Status = "IINACT could not create the timeline subscriber"; output.UnregisterFunc(); return; }
            connected = true;
            pi.GetIpcSubscriber<JObject, bool>("IINACT.IpcProvider." + name).InvokeAction(new JObject { ["call"] = "subscribe", ["events"] = new JArray("LogLine") });
            Status = "Connected to IINACT; waiting for matching combat logs";
        }
        catch (Exception ex)
        {
            Status = "IINACT unavailable: " + ex.GetType().Name;
            Disconnect();
            Interlocked.Exchange(ref this.providerDirty, 0);
        }
    }
    private bool OnData(JObject data)
    {
        if (Volatile.Read(ref disposed) != 0 || data["type"]?.ToString() != "LogLine") return true;
        var fields = (data["line"] as JArray)?.Select(value => value.ToString()).ToArray();
        if (fields is null || fields.Length == 0 || fields.Length > 500 || fields.Any(f => f.Length > 8192)) return true;
        var raw = data["rawLine"]?.ToString();
        if (fields.Sum(field => (long)field.Length) + (raw?.Length ?? 0) > 32768) return true;
        if (Interlocked.Increment(ref queued) > 256) { Interlocked.Decrement(ref queued); return true; }
        queue.Enqueue(new(fields, raw ?? string.Join('|', fields), raw, DateTime.UtcNow));
        return true;
    }
    public bool TryRead(out TimelineLogEvent value)
    {
        if (queue.TryDequeue(out var next)) { Interlocked.Decrement(ref queued); value = next; return true; }
        value = null!; return false;
    }
    public void Disconnect()
    {
        if (connected) { try { pi.GetIpcSubscriber<string, bool>("IINACT.Unsubscribe").InvokeFunc(name); } catch { } }
        connected = false;
        Interlocked.Exchange(ref this.providerDirty, 1);
        try { output?.UnregisterFunc(); } catch { }
        while (TryRead(out _)) { }
    }
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        this.pi.ActivePluginsChanged -= this.OnPluginsChanged;
        Disconnect();
    }
}
