using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using GamePlayerState = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState;
using static iFate.Windows.FateDisplayHelpers;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private readonly FateQuickObserver quickObserver = new();
    private DateTime quickRefreshUtc = DateTime.MinValue;
    private uint quickTerritory;
    private uint quickInstance = uint.MaxValue;
    private IReadOnlyList<FateQuickEntry> quickEntries = [];
    private IReadOnlyList<FateQuickEntry> sortedQuickEntries = [];
    private FateQuickSort quickSort;
    private int quickLimit;
    private string quickCurrency = string.Empty;
    private bool quickForlorn;
    private ulong quickProgressCharacter;

    private HudOverlaySnapshot AddQuickViewData(HudOverlaySnapshot snapshot)
    {
        var now = DateTime.UtcNow;
        var zone = this.clientState.TerritoryType;
        if (this.condition[ConditionFlag.BetweenAreas] || this.condition[ConditionFlag.BetweenAreas51])
            return snapshot with { ShowHud = false };
        if (!snapshot.HasLiveData || this.objectTable.LocalPlayer is null)
        {
            this.quickObserver.Reset(); this.quickEntries = []; this.sortedQuickEntries = []; this.quickCurrency = string.Empty;
            this.quickRefreshUtc = DateTime.MinValue; this.quickForlorn = false;
            return snapshot;
        }

        var refresh = zone != this.quickTerritory || this.quickInstance != this.clientState.Instance || (now - this.quickRefreshUtc).TotalMilliseconds >= 500;
        if (refresh)
        {
            if (zone != this.quickTerritory || this.quickProgressCharacter != this.playerState.ContentId)
            {
                this.quickProgressCharacter = this.playerState.ContentId;
                this.nextZoneRankRefresh = default;
                this.TickZoneRank(); // Reuse the existing cached/event-driven native achievement rank provider.
            }
            this.quickTerritory = zone; this.quickInstance = this.clientState.Instance; this.quickRefreshUtc = now;
            var live = this.fateTable.Where(f => f is not null && this.fateTable.IsValid(f) && f.TerritoryType.RowId == zone)
                .GroupBy(f => BuildFateKey(f!)).ToDictionary(g => g.Key, g => g.First()!, StringComparer.Ordinal);
            var waiting = live.Where(p => p.Value.StartTimeEpoch == 0).Select(p => p.Key).ToArray();
            this.quickForlorn = this.objectTable.OfType<Dalamud.Game.ClientState.Objects.Types.IBattleChara>()
                .Any(o => CombatPriorityPolicy.IsForlorn(o.NameId) && o.CurrentHp > 0 && o.IsTargetable);
            var alert = this.quickObserver.Update(zone, waiting, live.Count > 0, this.quickForlorn, now,
                TimeSpan.FromSeconds(Math.Clamp(this.configuration.HudQuietSeconds, 15, 3600)), (uint)this.clientState.Instance);
            if (this.configuration.HudForlornAlert && alert.ForlornSpawned)
                this.NotifyQuickView("Forlorn spotted nearby", 9);
            if (this.configuration.HudQuietSpawnAlert && alert.NewAfterQuiet)
                this.NotifyQuickView("A FATE appeared after the quiet period", 6);

            var player = this.objectTable.LocalPlayer;
            this.quickEntries = this.cachedAllFates.Where(f => f.TerritoryTypeRowId == zone && live.ContainsKey(f.Key)).Select(f =>
            {
                var current = live[f.Key];
                var isWaiting = current.StartTimeEpoch == 0;
                return new FateQuickEntry(f.Key, f.Name, f.FateTypeLabel, current.Level, current.HasBonus, f.PriorityScore,
                    current.Progress, Math.Max(0, current.TimeRemaining), Vector3.Distance(player.Position, current.Position),
                    isWaiting, this.quickObserver.WaitingSeconds(f.Key, now), FateQuickView.Bearing(player.Position, player.Rotation, current.Position))
                { IconId = current.MapIconId, HandInCount = current.HandInCount };
            }).ToArray();
            this.quickCurrency = this.configuration.HudShowCurrency ? this.BuildQuickCurrency() : string.Empty;
        }

        if (refresh || this.quickSort != this.configuration.HudFateSort || this.quickLimit != this.configuration.HudFateLimit)
        {
            this.quickSort = this.configuration.HudFateSort; this.quickLimit = this.configuration.HudFateLimit;
            this.sortedQuickEntries = FateQuickView.Sort(this.quickEntries, this.quickSort, this.quickLimit);
        }

        return snapshot with
        {
            Entries = this.sortedQuickEntries,
            TotalFates = this.quickEntries.Count, Currency = this.quickCurrency, ForlornNearby = this.quickForlorn,
            ActionStatus = this.routeActionStatus ?? string.Empty,
            IsFarmingRunning = this.configuration.EnableContinuousFateAutomation || this.farmingRun is { IsPaused: false },
            IsFarmingPaused = this.farmingRun is { IsPaused: true },
            CharacterProgress = HudProgressFormatting.Character(this.objectTable.LocalPlayer?.ClassJob.Value.Abbreviation.ToString() ?? "",
                this.GetCurrentPlayerLevel(), this.displaySessionResources.CurrentExp, this.displaySessionResources.NeededExp,
                this.displaySessionResourceCharacter == this.playerState.ContentId
                    && this.displaySessionResourceJob == (this.objectTable.LocalPlayer?.ClassJob.RowId ?? 0)
                    && this.displaySessionResources.Level == this.GetCurrentPlayerLevel()),
            RankProgress = HudProgressFormatting.Rank(this.GetZoneName(zone) ?? $"Zone {zone}",
                this.rankPaceZone == zone && this.rankPaceCharacter == this.playerState.ContentId ? this.currentZoneRank : null,
                this.zoneRankStatus, this.rankPaceProvisional),
            CompanionProgress = this.chocoboCompanion.ProgressMatches(this.playerState.ContentId)
                ? this.chocoboCompanion.Progress : HudProgressFormatting.Companion(0, 0, 0, 0, false),
            ShowHud = snapshot.ShowHud && !this.condition[ConditionFlag.BetweenAreas] && !this.condition[ConditionFlag.BetweenAreas51],
        };
    }

    private unsafe string BuildQuickCurrency()
    {
        var gems = this.GetBicolorGemstoneCount();
        var inventory = InventoryManager.Instance(); var state = GamePlayerState.Instance();
        if (inventory is null || state is null || state->GrandCompany == 0) return $"Gemstones {gems:N0}/1,500";
        var company = state->GrandCompany;
        return $"Gemstones {gems:N0}/1,500  |  Seals {inventory->GetCompanySeals(company):N0}/{inventory->GetMaxCompanySeals(company):N0}";
    }

    private void NotifyQuickView(string message, uint sound)
    {
        this.chatGui.Print(message, "iFate", null);
        UIGlobals.PlayChatSoundEffect(sound);
    }

    internal void ActivateQuickFate(string key, bool travel)
    {
        var fate = this.cachedAllFates.FirstOrDefault(f => f.Key == key && f.TerritoryTypeRowId == this.clientState.TerritoryType);
        if (fate is null || this.GetLiveFateByKey(key) is null)
        {
            this.SetRouteActionStatus("That FATE has ended or left the live list.", new Vector4(.92f, .42f, .42f, 1));
            return;
        }
        this.SelectTrackedFate(fate, ActivityJournalOrigin.Manual, "Quick view", travel ? "Quick-view travel" : "Quick-view map");
        if (travel) this.StartRouteToFate(fate);
        else this.OpenFateOnMap(fate);
    }

    internal void StartQuickFarming()
    {
        if (this.farmingRun is { IsPaused: true }) this.ResumeFarmingRun();
        else this.StartFarmingRun();
    }

    internal void StopQuickFarming()
    {
        if (this.farmingRun is not null) this.FinishFarmingRun("Stopped from the HUD overlay", performFinishAction: false);
        else this.MovementAutomation.StopEverythingFromUi("Stopped from the HUD overlay");
    }
}
