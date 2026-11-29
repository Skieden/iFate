using Dalamud.Bindings.ImGui;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private void DrawFarmingRuntimeSettings()
    {
        var s = this.configuration.FarmingRun;
        var changed = false;
        bool Toggle(string label, bool value, Action<bool> set) { if (!ResponsiveCheckbox(this.FarmingLabel(label), ref value)) return false; set(value); return true; }
        bool Number(string label, int value, int min, int max, Action<int> set) { ImGui.TextWrapped(this.FarmingLabel(label)); ImGui.SetNextItemWidth(-1); if (!ImGui.InputInt("##" + label, ref value)) return false; set(Math.Clamp(value, min, max)); return true; }
        changed |= Toggle("Collect objective items and hand them in", s.CollectItemsAndHandIn, v => s.CollectItemsAndHandIn = v);
        changed |= Toggle("Automatically recover failed combat providers", s.AutoRecoverCombat, v => s.AutoRecoverCombat = v);
        changed |= Toggle("Optimise FATE damage and clear speed", s.OptimizeFateClearSpeed, v => s.OptimizeFateClearSpeed = v);
        changed |= Number("Collection hand-in batch", s.CollectionBatchSize, 1, 99, v => s.CollectionBatchSize = v);
        changed |= Toggle("Revive and return to farming (party raise wait: 30 seconds)", s.ReviveAndReturn, v => s.ReviveAndReturn = v);
        changed |= Toggle("Recover stalled routes", s.RecoveryEnabled, v => s.RecoveryEnabled = v);
        changed |= Number("Stall timeout minutes", s.RescueAfterMinutes, 2, 30, v => s.RescueAfterMinutes = v);
        changed |= Toggle("Retry recoverable faults (maximum two retries)", s.ResumeAfterRecoverableFault, v => s.ResumeAfterRecoverableFault = v);
        changed |= Toggle("Blacklist FATEs after repeated deaths", s.BlacklistAfterDeaths, v => s.BlacklistAfterDeaths = v);
        changed |= Number("Deaths before blacklisting", s.DeathsBeforeBlacklist, 1, 10, v => s.DeathsBeforeBlacklist = v);
        ImGui.TextWrapped("Tanks gather eligible FATE enemies; survival thresholds suspend gathering. Limits below only constrain gathering, not target detection or retaliation.");
        changed |= Toggle("Limit tank gathering distance", s.LimitGatherDistance, v => s.LimitGatherDistance = v);
        if (s.LimitGatherDistance) changed |= Number("Tank gathering distance (metres)", (int)s.PullReach, 1, 300, v => s.PullReach = v);
        changed |= Toggle("Limit tank gathering mob count", s.LimitGatherCount, v => s.LimitGatherCount = v);
        if (s.LimitGatherCount) changed |= Number("Tank gathering mob count", s.PullMaximum, 1, 30, v => s.PullMaximum = v);
        changed |= Toggle("Resume automatically after leaving a duty", s.AutoResumeAfterDuty,
            v => { s.AutoResumeAfterDuty = v; if (!v) this.CancelDutyReturn(); });
        changed |= Toggle("Try standard BossMod after repeated hand-in failures", s.CollectionBossModFallback, v => s.CollectionBossModFallback = v);
        ImGui.TextWrapped("Target detection covers the entire selected FATE for enemies loaded by the game.");
        changed |= Number("Stop expanding pulls at FATE progress % (0 = off)", s.PullStopAtProgress, 0, 100, v => s.PullStopAtProgress = v);
        changed |= Toggle("Pause when a duty is ready", s.PauseOnDutyReady, v => s.PauseOnDutyReady = v);
        changed |= Toggle("Pause when party territory differs or is unknown", s.PauseWhenPartyElsewhere, v => s.PauseWhenPartyElsewhere = v);
        changed |= Toggle("Keep current zone while in a party", s.KeepPartyZone, v => s.KeepPartyZone = v);
        changed |= Toggle("Prefer party members' selected FATE targets", s.PreferPartyFateTargets, v => s.PreferPartyFateTargets = v);
        changed |= Number("Stop pulling below HP %", s.PullStopHp, 1, 98, v => s.PullStopHp = v);
        changed |= Number("Resume pulling above HP %", s.PullResumeHp, s.PullStopHp + 1, 100, v => s.PullResumeHp = v);
        changed |= Toggle("Mount while waiting", s.MountWhileWaiting, v => s.MountWhileWaiting = v);
        changed |= Toggle("Apply first gearset on start", s.ApplyGearsetOnStart, v => s.ApplyGearsetOnStart = v);
        changed |= Toggle("Continue with the last gearset after the queue", s.KeepLastGearsetGrinding, v => s.KeepLastGearsetGrinding = v);
        changed |= Toggle("Vary between the best three eligible FATEs", s.VaryFateSelection, v => s.VaryFateSelection = v);
        changed |= Toggle("Delay before choosing a new FATE", s.ReactionPacing, v => s.ReactionPacing = v);
        changed |= Number("Minimum reaction delay seconds", s.ReactionMinimumSeconds, 0, 60, v => s.ReactionMinimumSeconds = v);
        changed |= Number("Maximum reaction delay seconds", s.ReactionMaximumSeconds, s.ReactionMinimumSeconds, 60, v => s.ReactionMaximumSeconds = v);
        changed |= Toggle("Fly via a higher navmesh-checked waypoint", s.FlyHigher, v => s.FlyHigher = v);
        changed |= Number("Minimum flight height metres", s.FlyHeightMinimum, 1, 100, v => s.FlyHeightMinimum = v);
        changed |= Number("Maximum flight height metres", s.FlyHeightMaximum, s.FlyHeightMinimum, 100, v => s.FlyHeightMaximum = v);
        if (changed) this.configuration.Save();
    }
}

