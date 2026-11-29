using Dalamud.Bindings.ImGui;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private DateTime nextZoneRankRefresh;
    private uint rankPaceZone;
    private ulong rankPaceCharacter;
    private bool rankPaceProvisional;
    private SharedFateRankEstimate? currentZoneRank;
    private string zoneRankStatus = "Waiting for native achievement rank data";

    private void OnZoneRankChanged() { this.nextZoneRankRefresh = default; this.TickZoneRank(); }
    private void TickZoneRank()
    {
        var now = DateTime.UtcNow;
        if (now < this.nextZoneRankRefresh) return;
        this.nextZoneRankRefresh = now.AddSeconds(1);
        var zone = this.clientState.TerritoryType;
        if (!FarmingCatalog.RankAchievements.ContainsKey(zone))
        { this.currentZoneRank = null; this.zoneRankStatus = "Shared FATE ranks are unavailable in this zone"; return; }
        if (zone != this.rankPaceZone || this.rankPaceCharacter != this.playerState.ContentId)
        { this.rankPaceZone = zone; this.rankPaceCharacter = this.playerState.ContentId; this.currentZoneRank = null; }
        if (this.playerState.ContentId == 0) { this.currentZoneRank = null; return; }
        this.configuration.ZoneRankPaces ??= [];
        var saved = this.configuration.ZoneRankPaces.FirstOrDefault(p => p.Character == this.playerState.ContentId && p.Zone == zone);
        if (this.farmingRanks?.Available != true)
        { this.zoneRankStatus = "Shared FATE progress provider unavailable"; this.currentZoneRank = null; return; }
        this.farmingRanks.Request(this.playerState.ContentId, [zone]);
        if (this.farmingRanks.TryGet(zone, out var current, out var maximum))
        {
            if (saved is null)
            {
                saved = new ZoneRankPaceState { Character = this.playerState.ContentId, Zone = zone };
                this.configuration.ZoneRankPaces.Add(saved);
            }
            if (saved.Observe(current, maximum, now)) this.configuration.Save();
        }
        if (saved is null || saved.Maximum == 0)
        { this.zoneRankStatus = this.farmingRanks.HasTimedOut(zone) ? "Native rank reply timed out after three attempts; a gold clear, relog or reload can retry." : "Waiting for native achievement rank data"; return; }
        this.zoneRankStatus = this.farmingRanks.HasTimedOut(zone) ? "Native rank refresh timed out; showing saved progress and pace." : "Native achievement progress";
        this.rankPaceProvisional = saved.Provisional;
        // Territory IDs are stable across client languages; display names are not.
        this.currentZoneRank = SharedFateRankEstimate.Calculate((int)Math.Min(saved.Current, saved.Maximum), FarmingCatalog.UsesFourSharedFateRanks(zone), saved.GoldPerHour);
    }

    private void DrawCurrentZoneRank()
    {
        ImGui.TextColored(this.DashboardAccent, "SHARED FATE · CURRENT ZONE");
        ImGui.TextWrapped(this.clientState.IsLoggedIn ? this.GetZoneName(this.clientState.TerritoryType) : "Not logged in");
        if (this.nativeRewardObserver is { ReceiptsNeedingReview: > 0 } observer)
        {
            ImGui.TextWrapped($"{observer.ReceiptsNeedingReview} saved gold receipt(s) need review. Check diagnostics/storage before retrying.");
            if (ImGui.SmallButton("Retry saved gold receipts")) observer.RetryReviewedReceipts();
        }
        if (this.farmingRanks?.HasTimedOut(this.clientState.TerritoryType) == true)
        {
            ImGui.TextWrapped(this.zoneRankStatus);
            if (ImGui.SmallButton("Retry native rank request")) this.farmingRanks.Invalidate(this.clientState.TerritoryType);
        }
        if (this.currentZoneRank is not { } rank) { ImGui.TextWrapped(this.zoneRankStatus); return; }
        ImGui.TextWrapped($"Rank {rank.Rank} / {rank.MaximumRank} · {rank.RanksRemaining} rank(s) remaining");
        if (rank.Remaining == 0) { ImGui.TextWrapped("Maximum rank reached"); return; }
        ImGui.TextWrapped($"{rank.RankProgress} / {rank.RankRequirement} gold FATEs · {rank.Remaining} to rank {rank.Rank + 1}");
        ImGui.ProgressBar((float)rank.RankProgress / rank.RankRequirement, new System.Numerics.Vector2(-1, 7), "");
        ImGui.TextColored(this.DashboardMuted, rank.EstimatedTime is { } eta
            ? $"Estimated next rank: {(int)eta.TotalHours}h {eta.Minutes:00}m {(this.rankPaceProvisional ? "(first-clear estimate)" : "at this zone's observed gold-clear pace")}"
            : "Next rank ETA: waiting for a confirmed gold clear");
    }
}


