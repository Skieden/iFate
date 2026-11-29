using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private readonly Dictionary<string, string> farmingSelectionSkips = [];
    private readonly Dictionary<uint, int> farmingDeaths = [];
    private bool farmingWasDead;
    private string farmingReactionKey = "";
    private DateTime farmingReactionAfter;
    private DateTime farmingLastProgressUtc;
    private Vector3 farmingProgressPosition;
    private float farmingProgressValue;
    private string farmingRecoveryFate = "";
    private int farmingRescueAttempts;
    private uint farmingRecoveryTargetHp;
    private ulong farmingRecoveryTargetId;
    private int farmingRuntimeFailures;

    private IEnumerable<FateViewModel> EnumerateManagedFarmingCandidates()
    {
        if (this.farmingRun is null) return this.automationFates.Where(f => f.CanRoute);
        this.farmingSelectionSkips.Clear();
        var result = this.automationFates.Where(fate => this.ManagedRunAccepts(fate)).ToList();
        var s = this.configuration.FarmingRun;
        var preferred = result.Where(fate => !FarmingComparisonPolicies.DeferBonus(s.DeferFreshBonus, fate.HasBonus,
            fate.ProgressPercent, fate.TimeRemainingSeconds, s.DeferBonusMinutes)).ToList();
        if (preferred.Count > 0) result = preferred;
        if (s.SortOrder.Count > 0) result.Sort(this.CompareFarmingCandidates);
        if (s.VaryFateSelection && result.Count > 1)
        {
            // Only vary between FATEs that rank alike: similar distance, progress and bonus state.
            var best = result[0];
            var alike = 1;
            while (alike < result.Count && alike < 3 && FarmingComparisonPolicies.RanksAlike(best.Distance, best.ProgressPercent, best.HasBonus,
                result[alike].Distance, result[alike].ProgressPercent, result[alike].HasBonus)) alike++;
            var retained = result.FindIndex(0, alike, fate => fate.Key == this.farmingReactionKey);
            var selected = retained >= 0 ? retained : Random.Shared.Next(alike);
            (result[0], result[selected]) = (result[selected], result[0]);
        }
        return result;
    }

    private int CompareFarmingCandidates(FateViewModel a, FateViewModel b)
    {
        var twist = this.objectTable.LocalPlayer?.StatusList.Any(status => status.StatusId == 1288) == true;
        foreach (var entry in this.configuration.FarmingRun.SortOrder)
        {
            var comparison = entry.Criterion switch
            {
                FarmingSort.BonusWithTwist => (a.HasBonus && !twist).CompareTo(b.HasBonus && !twist),
                FarmingSort.Progress => a.ProgressPercent.CompareTo(b.ProgressPercent),
                FarmingSort.Bonus => a.HasBonus.CompareTo(b.HasBonus),
                FarmingSort.Urgency => (a.TimeRemainingSeconds is > 0 and < 180).CompareTo(b.TimeRemainingSeconds is > 0 and < 180),
                FarmingSort.Distance => a.Distance.CompareTo(b.Distance),
                FarmingSort.TimeRemaining => a.TimeRemainingSeconds.CompareTo(b.TimeRemainingSeconds),
                FarmingSort.Level => a.MinLevel.CompareTo(b.MinLevel),
                _ => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase),
            };
            if (comparison != 0) return entry.Descending ? -comparison : comparison;
        }
        return string.Compare(a.Key, b.Key, StringComparison.Ordinal);
    }

    private unsafe string? FarmingCandidateExclusion(FateViewModel fate)
    {
        if (this.farmingRun is null) return null;
        var s = this.configuration.FarmingRun;
        if (!this.farmingAutomaticReady) return this.farmingAutomaticDetail;
        if (s.AutomaticGoal.Length > 0 && !this.farmingAutomaticZones.Contains(fate.TerritoryTypeRowId)) return "Goal has no remaining drops in this zone";
        var live = this.GetLiveFateByKey(fate.Key);
        if (live is null || !fate.CanRoute) return "No longer available for routing";
        if (s.BlacklistedFates.Contains(live.FateId)) return "Excluded FATE";
        var expansion = this.dataManager.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>().GetRowOrDefault(fate.TerritoryTypeRowId)?.ExVersion.RowId ?? uint.MaxValue;
        if (s.ExcludedTypes.Contains((int)fate.Behavior)
            || FarmingParityPolicy.Excluded(s.TypeBlacklistGroups, fate.TerritoryTypeRowId, expansion, (int)fate.Behavior)) return "Excluded objective type";
        if (this.configuration.EnforcePlayerLevelRequirementForFates && !this.IsFateEligibleForPlayerLevel(fate, this.GetCurrentPlayerLevel())) return "Current job is below the required level";
        if (!fate.IsWaitingForStart && fate.TimeRemainingSeconds < Math.Max(0, s.MinimumSecondsLeft)) return "Too little time remaining";
        if (fate.ProgressPercent > Math.Clamp(s.MaximumProgress, 0, 100)) return "Progress above limit";
        if (fate.MinLevel < s.MinimumLevel || fate.MinLevel > s.MaximumLevel) return "Outside level window";
        if (s.RelativeLevelFilter && (fate.MinLevel < this.GetCurrentPlayerLevel() - s.LevelsBelow || fate.MinLevel > this.GetCurrentPlayerLevel() + s.LevelsAbove)) return "Outside relative level band";
        if (s.MaximumFateDurationSeconds > 0 && live.Duration > s.MaximumFateDurationSeconds) return "Duration above limit";
        var context = (FateContext*)live.Address;
        if (context != null && s.ExcludedRules.Contains(context->Rule)) return "Excluded FATE rule";
        return null;
    }

    private bool FarmingReactionReady(string key)
    {
        if (this.farmingRun is null || !this.configuration.FarmingRun.ReactionPacing) return true;
        if (key != this.farmingReactionKey)
        {
            this.farmingReactionKey = key;
            var s = this.configuration.FarmingRun;
            var min = Math.Clamp(s.ReactionMinimumSeconds, 0, 60); var max = Math.Clamp(s.ReactionMaximumSeconds, min, 60);
            this.farmingReactionAfter = DateTime.UtcNow.AddSeconds(Random.Shared.Next(min, max + 1));
        }
        return DateTime.UtcNow >= this.farmingReactionAfter;
    }

    private void ObserveFarmingDeath()
    {
        var dead = this.objectTable.LocalPlayer?.IsDead == true;
        if (this.farmingRun is not null && dead && !this.farmingWasDead)
        {
            var key = this.activeFateInteraction?.FateKey;
            var live = key is null ? null : this.GetLiveFateByKey(key);
            if (live is not null)
            {
                var count = this.farmingDeaths[live.FateId] = this.farmingDeaths.GetValueOrDefault(live.FateId) + 1;
                var s = this.configuration.FarmingRun;
                if (s.BlacklistAfterDeaths && count >= Math.Max(1, s.DeathsBeforeBlacklist) && !s.BlacklistedFates.Contains(live.FateId))
                { s.BlacklistedFates.Add(live.FateId); this.configuration.Save(); this.farmingRunStatus = $"Excluded {live.Name} after {count} deaths."; }
            }
            this.MovementAutomation.movementIpc.StopPath();
            this.farmingRescueAttempts++;
        }
        this.farmingWasDead = dead;
    }

    private bool TickFarmingRecovery()
    {
        var s = this.configuration.FarmingRun;
        if (!s.RecoveryEnabled || this.farmingRun is null || this.farmingTripNpc is not null) return false;
        var now = DateTime.UtcNow; var player = this.objectTable.LocalPlayer;
        if (player is null) return false;
        var key = this.activeFateInteraction?.FateKey ?? this.MovementAutomation.activeRoute?.FateKey ?? "";
        var live = key.Length == 0 ? null : this.GetLiveFateByKey(key);
        var progress = live?.Progress ?? 0;
        var target = this.targetManager.Target as Dalamud.Game.ClientState.Objects.Types.IBattleChara;
        var damaging = target is not null && (target.GameObjectId != this.farmingRecoveryTargetId || target.CurrentHp < this.farmingRecoveryTargetHp);
        this.farmingRecoveryTargetId = target?.GameObjectId ?? 0; this.farmingRecoveryTargetHp = target?.CurrentHp ?? 0;
        if (damaging || key != this.farmingRecoveryFate || Vector3.Distance(player.Position, this.farmingProgressPosition) > 2 || progress > this.farmingProgressValue
            || this.condition[ConditionFlag.Casting])
        {
            this.farmingRecoveryFate = key; this.farmingProgressPosition = player.Position; this.farmingProgressValue = progress; this.farmingLastProgressUtc = now;
        }
        if (key.Length == 0 || now - this.farmingLastProgressUtc < TimeSpan.FromMinutes(Math.Clamp(s.RescueAfterMinutes, 2, 30))) return false;
        if (++this.farmingRescueAttempts > 2)
        { this.PauseFarmingRun(); this.farmingRunStatus = "Repeated farming stalls; run paused."; return true; }
        if (this.condition[ConditionFlag.InCombat]) { this.PauseFarmingRun(); this.farmingRunStatus = "Combat made no progress; run paused."; return true; }
        this.MovementAutomation.ForceStopAllCombatEngines();
        this.StopMovementInternal(clearRoute: true);
        this.pendingFateChainContinuation = null;
        this.farmingLastProgressUtc = now;
        if (!this.condition[ConditionFlag.InCombat])
        { this.TryExecuteGameCommand("/return"); this.farmingActionAfter = now.AddSeconds(20); }
        this.farmingRunStatus = "Recovering from a stalled FATE route.";
        return true;
    }

    private void DrawFarmingSelectionSettings()
    {
        var s = this.configuration.FarmingRun;
        void Save() => this.configuration.Save();
        var duration = s.MaximumFateDurationSeconds; if (ResponsiveInputInt(this.FarmingLabel("Maximum FATE duration (seconds, 0 = off)"), ref duration)) { s.MaximumFateDurationSeconds = Math.Max(0, duration); Save(); }
        var relative = s.RelativeLevelFilter; if (ResponsiveCheckbox(this.FarmingLabel("Use a level band around my current job"), ref relative)) { s.RelativeLevelFilter = relative; Save(); }
        var below = s.LevelsBelow; if (ResponsiveSliderInt(this.FarmingLabel("Levels below"), ref below, 0, 99)) { s.LevelsBelow = below; Save(); }
        var above = s.LevelsAbove; if (ResponsiveSliderInt(this.FarmingLabel("Levels above"), ref above, 0, 99)) { s.LevelsAbove = above; Save(); }
        var defer = s.DeferFreshBonus; if (ResponsiveCheckbox(this.FarmingLabel("Wait before joining fresh bonus FATEs"), ref defer)) { s.DeferFreshBonus = defer; Save(); }
        var minutes = s.DeferBonusMinutes; if (ResponsiveInputInt(this.FarmingLabel("Join bonus FATEs below minutes remaining"), ref minutes)) { s.DeferBonusMinutes = Math.Clamp(minutes, 0, 30); Save(); }
        this.DrawFateTypeBlacklistGroups();
        if (ImGui.BeginCombo(this.FarmingLabel("Exclude current FATE rule"), "Choose objective rule"))
        {
            foreach (var fate in this.fateTable.Where(fate => fate is not null))
            {
                unsafe { var context = (FateContext*)fate.Address; if (context != null && ImGui.Selectable($"{fate.Name} (rule {context->Rule})")) { if (!s.ExcludedRules.Contains(context->Rule)) s.ExcludedRules.Add(context->Rule); Save(); } }
            }
            ImGui.EndCombo();
        }
        foreach (var rule in s.ExcludedRules.ToArray()) if (ImGui.SmallButton($"Allow rule {rule}")) { s.ExcludedRules.Remove(rule); Save(); }
        for (var i = 0; i < s.SortOrder.Count; i++)
        {
            ImGui.PushID(i); var entry = s.SortOrder[i]; var criterion = (int)entry.Criterion; var descending = entry.Descending;
            if (ImGui.Combo(this.FarmingLabel("Priority"), ref criterion, this.FarmingChoices("Bonus with Twist\0Progress\0Bonus\0Urgency\0Distance\0Time remaining\0Level\0Name\0"))) { entry.Criterion = (FarmingSort)criterion; Save(); }
            if (ResponsiveCheckbox(this.FarmingLabel("Descending"), ref descending)) { entry.Descending = descending; Save(); }
            if (ImGui.SmallButton(this.FarmingLabel("Up")) && i > 0) { (s.SortOrder[i], s.SortOrder[i - 1]) = (s.SortOrder[i - 1], s.SortOrder[i]); Save(); }
            ImGui.SameLine(); if (ImGui.SmallButton(this.FarmingLabel("Remove priority"))) { s.SortOrder.RemoveAt(i--); Save(); } ImGui.PopID();
        }
        if (ImGui.Button(this.FarmingLabel("Add priority")) && s.SortOrder.Count < 8) { s.SortOrder.Add(new() { Criterion = FarmingSort.Distance }); Save(); }
        if (ImGui.CollapsingHeader(this.FarmingLabel("Why FATEs were skipped"))) foreach (var skip in this.farmingSelectionSkips.Take(30)) ImGui.TextUnformatted($"{skip.Key}: {skip.Value}");
    }
    private void OnFarmingRuntimeFailure(string phase)
    {
        if (this.farmingRun is null || this.farmingRun.IsPaused) return;
        var s = this.configuration.FarmingRun;
        if (!s.ResumeAfterRecoverableFault || ++this.farmingRuntimeFailures > 2)
        { this.PauseFarmingRun(); this.farmingRunStatus = $"{phase} failed; run paused."; return; }
        this.MovementAutomation.ForceStopAllCombatEngines();
        this.StopMovementInternal(clearRoute: true);
        this.pendingFateChainContinuation = null;
        this.farmingActionAfter = DateTime.UtcNow.AddSeconds(10);
        this.farmingRunStatus = $"Retrying after recoverable failure in {phase}.";
    }



}
