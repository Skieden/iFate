using Dalamud.Plugin;

namespace iFate.Services;

// Structural DTO used by TextAdvance's documented external-control IPC.
public sealed class TextAdvanceOptions
{
    public bool? EnableTalkSkip = true;
    public bool? EnableRequestFill = true;
    public bool? EnableRequestHandin = true;
}

internal sealed class TextAdvanceIpcClient : IDisposable
{
    public sealed record RuntimeState(bool? Enabled, bool? Paused, bool? ExternalControl, bool? TalkSkip, bool? RequestFill, bool? RequestHandin)
    {
        public bool CanAdvanceDialogue => this.Enabled == true && this.Paused == false && this.TalkSkip == true;
        public bool Ready => this.Enabled == true && this.Paused == false
            && this.TalkSkip == true && this.RequestFill == true && this.RequestHandin == true;
    }
    public const string Scope = "iFate";
    private readonly IIpcProvider provider;
    private readonly IDalamudPluginInterface? pi;
    private int dirty = 1;
    private bool available;
    public bool Armed { get; private set; }
    public string Status { get; private set; } = "TextAdvance required";
    public RuntimeState State { get; private set; } = new(null, null, null, null, null, null);
    public string[] BlockedBy { get; private set; } = [];
    public RuntimeState ReadState()
    {
        bool? Query(string name) => IpcSubscriberHelper.TryInvokeObject<bool>(this.Gate(name, typeof(bool)), out var value) ? value : null;
        this.State = new(Query("IsEnabled"), Query("IsPaused"), Query("IsInExternalControl"), Query("GetEnableTalkSkip"), Query("GetEnableRequestFill"), Query("GetEnableRequestHandin"));
        this.BlockedBy = this.pi is not null && this.pi.TryGetData<HashSet<string>>("TextAdvance.StopRequests", out var blockers)
            ? blockers.ToArray() : [];
        return this.State;
    }
    public bool VerifyReady()
    {
        if (this.ReadState().Ready && this.Armed && this.State.ExternalControl == true) return true;
        this.Status = this.State.Paused == true
            ? $"TextAdvance is paused{(this.BlockedBy.Length > 0 ? " by " + string.Join(", ", this.BlockedBy) : " by another plugin")}; dialogue cannot advance"
            : $"TextAdvance is not ready: enabled={this.State.Enabled}, external={this.State.ExternalControl}, talk={this.State.TalkSkip}, fill={this.State.RequestFill}, hand-over={this.State.RequestHandin}";
        return false;
    }
    internal TextAdvanceIpcClient(IIpcProvider provider) => this.provider = provider;
    public TextAdvanceIpcClient(IDalamudPluginInterface pi) : this(new DefaultIpcProvider(pi))
    { this.pi = pi; pi.ActivePluginsChanged += this.OnPluginsChanged; }
    private void OnPluginsChanged(IActivePluginsChangedEventArgs _) => Interlocked.Exchange(ref this.dirty, 1);
    private object? Gate(string name, params Type[] types)
    { try { return this.provider.GetSubscriber("TextAdvance." + name, types); } catch { return null; } }
    private static bool HasFunction(object? gate)
    { try { return gate?.GetType().GetProperty("HasFunction")?.GetValue(gate) is true; } catch { return false; } }
    public bool Available
    {
        get
        {
            if (Interlocked.Exchange(ref this.dirty, 0) != 0)
            {
                this.available = HasFunction(this.Gate("EnableExternalControl", typeof(string), typeof(TextAdvanceOptions), typeof(bool)))
                    && HasFunction(this.Gate("DisableExternalControl", typeof(string), typeof(bool)));
                if (!this.available) { this.Armed = false; this.Status = "TextAdvance is missing, unloaded or its external-control IPC is unavailable"; }
                else if (!this.Armed) this.Status = "TextAdvance ready";
            }
            return this.available;
        }
    }
    public bool TryAcquire()
    {
        if (!this.Available) return false;
        if (this.Armed) return true;
        var accepted = IpcSubscriberHelper.TryInvokeObject<bool>(this.Gate("EnableExternalControl", typeof(string), typeof(TextAdvanceOptions), typeof(bool)),
            out var result, Scope, new TextAdvanceOptions()) && result;
        this.Armed = accepted;
        this.Status = accepted ? "TextAdvance controlled by iFate: dialogue, request fill and hand-over"
            : "TextAdvance rejected iFate control; another plugin may own it";
        if (accepted && !this.VerifyReady())
        {
            var reason = this.Status;
            this.Release(); this.Status = reason;
            return false;
        }
        return accepted;
    }
    public void Release()
    {
        if (!this.Armed) return;
        var released = IpcSubscriberHelper.TryInvokeObject<bool>(this.Gate("DisableExternalControl", typeof(string), typeof(bool)), out var result, Scope) && result;
        this.Armed = false;
        this.ReadState();
        this.Status = released ? $"TextAdvance scope released; {(this.State.Enabled == true ? "globally enabled" : "disabled outside iFate control")}" : "TextAdvance scope release unavailable or no longer owned by iFate";
    }
    public void Dispose()
    {
        this.Release();
        if (this.pi is not null) this.pi.ActivePluginsChanged -= this.OnPluginsChanged;
    }
}
