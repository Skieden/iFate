using System.Collections.Concurrent;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.UI;

namespace iFate.Services;

/// <summary>Native achievement replies; requests are queued once per invalidation, never periodically refreshed.</summary>
internal sealed class FarmingRankProgress : IDisposable
{
    private readonly IFramework framework;
    private readonly IClientState client;
    private readonly IPlayerState player;
    private readonly IPluginLog log;
    private readonly Achievement.Delegates.ReceiveAchievementProgress detour;
    private Hook<Achievement.Delegates.ReceiveAchievementProgress>? hook;
    private readonly NativeCallbackRoot detourRoot;
    private readonly Dictionary<uint, (uint Current, uint Maximum)> progress = [];
    private readonly HashSet<uint> requested = [];
    private readonly Queue<uint> requests = [];
    private readonly Dictionary<uint, ReplyRequestBudget> replyBudgets = [];
    private readonly CancellationTokenSource replyLifetime = new();
    private readonly ConcurrentDictionary<uint, (ulong Character, uint Current, uint Maximum)> replies = [];
    private readonly HashSet<uint> knownIds = FarmingCatalog.RankAchievements.Values.ToHashSet();
    private ulong character;
    private int disposed;
    private bool initialRequest = true;
    public bool Available => Volatile.Read(ref this.disposed) == 0 && this.hook?.IsEnabled == true;
    public event Action? Changed;

    public unsafe FarmingRankProgress(IGameInteropProvider interop, IFramework framework, IClientState client, IPlayerState player, IPluginLog log)
    {
        this.framework = framework; this.client = client; this.player = player; this.log = log;
        this.detour = this.OnProgress;
        // Explicit strong root precedes hook installation and survives until native detachment completes.
        this.detourRoot = new NativeCallbackRoot(this.detour);
        using var startup = new StartupCleanup(ex => log.Error(ex, "Rank provider startup rollback failed."));
        startup.Add(this.Dispose);
        try
        {
            var address = Achievement.Addresses.ReceiveAchievementProgress.Value;
            if (address == nint.Zero) throw new InvalidOperationException("Achievement reply address is unresolved.");
            this.hook = interop.HookFromAddress(address, this.detour);
            this.hook.Enable();
        }
        catch (Exception ex)
        {
            this.Dispose();
            log.Warning(ex, "Native Shared FATE rank hook unavailable; rank automation remains blocked.");
            return;
        }
        framework.Update += this.OnFrameworkUpdate;
        client.TerritoryChanged += this.OnTerritoryChanged;
        client.Logout += this.OnLogout;
        startup.Commit();
    }

    private void EnsureCharacter()
    {
        if (this.character == this.player.ContentId) return;
        Volatile.Write(ref this.character, this.player.ContentId);
        this.initialRequest = true;
        this.progress.Clear(); this.requested.Clear(); this.requests.Clear(); this.replies.Clear(); this.replyBudgets.Clear();
    }
    private void OnLogout(int type, int code) { Volatile.Write(ref this.character, 0); this.initialRequest = true; this.progress.Clear(); this.requested.Clear(); this.requests.Clear(); this.replies.Clear(); this.replyBudgets.Clear(); this.Changed?.Invoke(); }
    private void OnTerritoryChanged(uint zone) { this.EnsureCharacter(); this.Request(this.player.ContentId, [zone]); this.Changed?.Invoke(); }
    public void Request(ulong characterId, IEnumerable<uint> zones)
    {
        if (!this.Available || characterId == 0 || characterId != this.player.ContentId) return;
        this.EnsureCharacter();
        foreach (var zone in zones)
            if (FarmingCatalog.RankAchievements.TryGetValue(zone, out var id) && this.requested.Add(id)) this.requests.Enqueue(id);
    }
    public void Invalidate(uint zone)
    {
        if (!FarmingCatalog.RankAchievements.TryGetValue(zone, out var id)) return;
        if (this.requests.Contains(id)) return;
        this.requested.Remove(id);
        this.replyBudgets.Remove(id);
        this.Request(this.player.ContentId, [zone]);
    }
    private unsafe void OnProgress(Achievement* receiver, uint id, uint current, uint maximum)
    {
        // Preserve the game's handler exactly once; do not invoke UI, subscribers or requests inside the native callback.
        this.hook!.Original(receiver, id, current, maximum);
        if (Volatile.Read(ref this.disposed) != 0 || !this.knownIds.Contains(id) || maximum == 0 || current > maximum) return;
        var replyCharacter = Volatile.Read(ref this.character);
        if (replyCharacter == 0) return;
        try { this.replies[id] = (replyCharacter, current, maximum); }
        catch (Exception ex) { this.log.Warning(ex, "Could not queue native achievement reply."); }
    }
    private unsafe void OnFrameworkUpdate(IFramework frameworkUpdate)
    {
        if (!this.Available || !this.client.IsLoggedIn || this.player.ContentId == 0) return;
        this.EnsureCharacter();
        if (this.initialRequest) { this.initialRequest = false; this.Request(this.player.ContentId, [this.client.TerritoryType]); }
        var changed = false;
        foreach (var id in this.replies.Keys)
            if (this.replies.TryRemove(id, out var reply) && reply.Character == this.character)
            { if (this.replyBudgets.TryGetValue(id, out var budget)) budget.Complete(); this.progress[id] = (reply.Current, reply.Maximum); changed = true; }
        if (changed)
        {
            try { this.Changed?.Invoke(); }
            catch (Exception ex) { this.log.Warning(ex, "Rank update subscriber failed."); }
        }
        if (this.requests.Count == 0) return;
        var achievement = Achievement.Instance();
        if (achievement == null) return;
        var request = this.requests.Dequeue();
        if (!this.replyBudgets.TryGetValue(request, out var outstanding)) this.replyBudgets[request] = outstanding = new();
        var ticket = outstanding.Sent();
        // Schedule the deadline before dispatch so even a managed dispatch failure cannot suppress this ID forever.
        _ = this.WaitForReplyDeadline(request, this.character, outstanding, ticket);
        achievement->RequestAchievementProgress(request);
    }
    private async Task WaitForReplyDeadline(uint id, ulong owner, ReplyRequestBudget budget, long ticket)
    {
        try
        {
            await this.framework.RunOnTick(() =>
            {
                if (!this.Available || owner != this.character || owner != this.player.ContentId
                    || !this.replyBudgets.TryGetValue(id, out var current) || !ReferenceEquals(current, budget)
                    || this.replies.ContainsKey(id)) return;
                if (budget.Timeout(ticket)) this.requests.Enqueue(id);
                else if (budget.TimedOut)
                {
                    this.log.Warning("Native rank request {Achievement} received no valid reply after three attempts.", id);
                    this.Changed?.Invoke();
                }
            }, TimeSpan.FromSeconds(10), cancellationToken: this.replyLifetime.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { this.log.Warning(ex, "Rank reply deadline failed."); }
    }
    public bool HasTimedOut(uint zone) => FarmingCatalog.RankAchievements.TryGetValue(zone, out var id)
        && this.replyBudgets.TryGetValue(id, out var budget) && budget.TimedOut;
    public bool TryGet(uint zone, out uint current, out uint maximum)
    {
        this.EnsureCharacter();
        if (this.Available && FarmingCatalog.RankAchievements.TryGetValue(zone, out var id) && this.progress.TryGetValue(id, out var value))
        { current = value.Current; maximum = value.Maximum; return true; }
        current = maximum = 0; return false;
    }
    public void Dispose()
    {
        if (Interlocked.Exchange(ref this.disposed, 1) != 0) return;
        try { this.replyLifetime.Cancel(); }
        catch (Exception ex) { this.log.Warning(ex, "Rank timeout cancellation failed; continuing native hook detachment."); }
        finally { this.replyLifetime.Dispose(); }
        this.framework.Update -= this.OnFrameworkUpdate;
        this.client.TerritoryChanged -= this.OnTerritoryChanged;
        this.client.Logout -= this.OnLogout;
        try
        {
            this.detourRoot.ReleaseAfter(() => { this.hook?.Disable(); this.hook?.Dispose(); });
        }
        catch (Exception ex) { this.log.Error(ex, "Rank hook detach failed; retaining its delegate root for safety."); }
        GC.KeepAlive(this.detour);
        this.progress.Clear(); this.requests.Clear(); this.requested.Clear(); this.replies.Clear(); this.replyBudgets.Clear(); this.Changed = null;
    }
}
