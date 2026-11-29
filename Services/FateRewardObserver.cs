using System.Collections.Concurrent;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;

namespace iFate.Services;

/// <summary>Copies scalar reward data during managed addon events; no native detour or recurring reward scan.</summary>
internal sealed class FateRewardObserver : IDisposable
{
    private readonly IAddonLifecycle lifecycle;
    private readonly IFramework framework;
    private readonly IClientState client;
    private readonly IPlayerState player;
    private readonly IPluginLog log;
    private readonly Action<NativeFateReward> receive;
    private readonly ConcurrentQueue<NativeFateReward> pending = new();
    private readonly NativeRewardInbox? inbox;
    private readonly CancellationTokenSource deliveryLifetime = new();
    private bool retryScheduled;
    private int deliveryFailures;
    public int ReceiptsNeedingReview => this.inbox?.ReviewCount ?? 0;
    public void RetryReviewedReceipts()
    {
        try
        {
            this.inbox?.RetryReviewed(this.player.ContentId);
            this.deliveryFailures = 0; this.retryScheduled = false;
        }
        catch (Exception ex) { this.log.Warning(ex, "Could not reset reviewed gold receipts; journal retained."); }
    }
    private readonly AddonEvent[] events = [AddonEvent.PreSetup, AddonEvent.PostSetup, AddonEvent.PreRefresh, AddonEvent.PostRefresh];
    private bool disposed;
    public string LastObservation { get; private set; } = "Waiting for a native FATE reward";
    public FateRewardObserver(IAddonLifecycle lifecycle, IFramework framework, IClientState client, IPlayerState player, IPluginLog log, Action<NativeFateReward> receive, string journalPath)
    {
        this.lifecycle = lifecycle; this.framework = framework; this.client = client; this.player = player; this.log = log; this.receive = receive;
        try { this.inbox = NativeRewardInbox.Open(journalPath); }
        catch (Exception ex) { this.LastObservation = "Native reward journal unreadable; preserved for review."; log.Error(ex, "Native reward delivery disabled; journal preserved at {Path}.", journalPath); }
        using var startup = new StartupCleanup(ex => log.Warning(ex, "FATE reward listener startup rollback failed."));
        foreach (var e in this.events)
        {
            lifecycle.RegisterListener(e, "FateReward", this.OnReward);
            startup.Add(() => lifecycle.UnregisterListener(e, "FateReward", this.OnReward));
        }
        framework.Update += this.Deliver;
        startup.Commit();
    }
    private unsafe void OnReward(AddonEvent e, AddonArgs args)
    {
        if (this.disposed || !this.client.IsLoggedIn || this.player.ContentId == 0) return;
        var agent = AgentFateReward.Instance();
        if (agent == null || agent->Rewards.LongCount is < 1 or > 16) return;
        for (var i = 0; i < agent->Rewards.LongCount; i++)
        {
            ref var reward = ref agent->Rewards[i];
            if (reward.Type != AgentFateReward.RewardType.FateReward || reward.Id == 0) continue;
            if (this.pending.Count >= 64) break;
            this.pending.Enqueue(new(reward.Id, this.client.TerritoryType, reward.Medal, reward.IsSuccess,
                reward.Name.ToString(), DateTime.UtcNow, this.player.ContentId));
        }
    }
    private void Deliver(IFramework frameworkUpdate)
    {
        if (this.disposed || this.retryScheduled || this.inbox is null || !this.client.IsLoggedIn || this.player.ContentId == 0) return;
        try
        {
            for (var i = 0; i < 8 && this.pending.TryPeek(out var reward); ++i)
            {
                this.inbox.Enqueue(reward); // Keep the volatile entry until its durable receipt exists.
                this.pending.TryDequeue(out _);
            }
            if (this.inbox.DeliverOne(this.player.ContentId, this.receive))
            {
                this.deliveryFailures = 0;
                this.LastObservation = "Native gold receipt applied and acknowledged in its durable journal.";
            }
            if (this.inbox.ReviewCount > 0) this.LastObservation = $"{this.inbox.ReviewCount} native gold receipt(s) need review after three delivery attempts; journal retained.";
        }
        catch (Exception ex)
        {
            this.LastObservation = "Native gold delivery failed; receipt retained for bounded retry/review.";
            this.log.Warning(ex, "Native FATE reward delivery failed; no success acknowledgement was recorded.");
            this.retryScheduled = true;
            if (++this.deliveryFailures < 3 || this.inbox.ReviewCount > 0) _ = this.RetryDeliveryAsync();
            else this.LastObservation = "Gold receipt storage failed three times; delivery held. Review disk access before retrying or reloading.";
        }
    }
    private async Task RetryDeliveryAsync()
    {
        try { await this.framework.RunOnTick(() => this.retryScheduled = false, TimeSpan.FromSeconds(2), cancellationToken: this.deliveryLifetime.Token); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { this.log.Warning(ex, "Native reward retry scheduling failed; journal retained."); }
    }
    public void Dispose()
    {
        if (this.disposed) return;
        this.disposed = true;
        try { this.deliveryLifetime.Cancel(); }
        catch (Exception ex) { this.log.Warning(ex, "Reward retry cancellation failed; continuing listener removal."); }
        finally { this.deliveryLifetime.Dispose(); }
        foreach (var e in this.events)
        {
            try { this.lifecycle.UnregisterListener(e, "FateReward", this.OnReward); }
            catch (Exception ex) { this.log.Warning(ex, "Could not unregister FATE reward listener {Event}; continuing cleanup.", e); }
        }
        this.framework.Update -= this.Deliver;
        while (this.pending.TryDequeue(out _)) { }
    }
}
