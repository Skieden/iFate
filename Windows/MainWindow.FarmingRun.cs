using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using iFate.Services;
using Lumina.Excel.Sheets;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    internal int ManagedFarmingFlightHeight => this.farmingRun is not { IsPaused: false } || !this.configuration.FarmingRun.FlyHigher ? 0
        : Random.Shared.Next(Math.Clamp(this.configuration.FarmingRun.FlyHeightMinimum, 1, 100), Math.Clamp(this.configuration.FarmingRun.FlyHeightMaximum, Math.Clamp(this.configuration.FarmingRun.FlyHeightMinimum, 1, 100), 100) + 1);
    internal bool UseFarmingEconomyTravel => this.farmingRun is not null && this.configuration.FarmingRun.EconomyTravel;
    private FarmingRun? farmingRun;
    private DateTime lastFarmingRunTick;
    private DateTime? farmingZoneEmptySince;
    private readonly Dictionary<uint, int> farmingZoneTeleportFailures = [];
    private DateTime farmingActionAfter;
    private uint farmingZone;
    private int farmingZoneBaseline;
    private int farmingGearsetIndex;
    private bool farmingInitialGearsetChecked;
    private string farmingRunStatus = "No managed run. Configure the plan, then start.";
    private FarmingFinishAction? pendingFarmingFinish;

    internal void CancelFarmingOwnedWork()
    {
        this.CancelDutyReturn();
        this.pendingFarmingFinish = null;
        this.timelineSuspendedByStop = true;
        this.textAdvanceFateKey = "";
        this.farmingInviteKey = "";
        void Release(System.Action action)
        {
            try { action(); }
            catch (Exception ex)
            {
                try { this.pluginLog.Warning(ex, "Farming cleanup failed; continuing remaining releases."); }
                catch { }
            }
        }
        Release(this.textAdvance.Release);
        Release(this.StopInventoryMaintenance);
        Release(this.StopTransitRetaliation);
        Release(this.chocoboCompanion.Reset);
        Release(this.ResetCombatTimeline);
        Release(() => this.StopOccultAssistance("Interrupted by stop/pause."));
        Release(this.CancelFarmingTravel);
        Release(this.ClearFarmingRevive);
        Release(this.CancelFarmingBreak);
        Release(this.ReleaseFarmingStrategies);
        Release(this.ReleaseBossModDamageStrategies);
        Release(this.ReleaseViperDashStrategy);
        Release(this.ReleaseFateObstacleMap);
        Release(this.ClearFarmingCollection);
        Release(this.CancelFarmingTrip);
    }
    internal bool HandleFarmingCommand(string argument)
    {
        var command = argument.Trim().ToLowerInvariant();
        if (command is "panel" or "compact") { this.SetControlPanelMode(true); this.IsOpen = true; return true; }
        if (command is "workspace" or "overview" or "tracker" or "intel" or "routes" or "progress" or "diagnostics" or "console" or "history" or "plugins" or "release")
        {
            this.configuration.UseFarmingDashboard = false; this.configuration.UseModernWorkspace = true; this.configuration.UseControlPanelMode = false;
            this.SetWorkspacePage(command switch { "tracker" => "Live FATEs", "intel" => "Intel", "routes" => "Routes", "progress" => "Progress", "diagnostics" => "Diagnostics", "console" => "Console", "history" => "History", "plugins" => "Plugins", "release" => "Release notes", _ => "Overview" });
            this.IsOpen = true; return true;
        }
        if (command.StartsWith("run ") && int.TryParse(command[4..], out var count) && count > 0 && this.farmingRun is null)
        { this.configuration.FarmingRun.FateLimit = Math.Clamp(count, 1, 10000); this.configuration.Save(); this.StartFarmingRun(); return true; }
        if (command is "config" or "deps" or "stats" or "changelog" or "about")
        { this.ShowFarmingDashboardPage(command switch { "deps" => "Plugins", "stats" => "History", "changelog" => "Changelog", "about" => "About", _ => "Settings" }); this.farmingToolsOpen = false; return true; }
        switch (command)
        {
            case "start": this.StartFarmingRun(); return true;
            case "pause": this.PauseFarmingRun(); return true;
            case "resume": this.ResumeFarmingRun(); return true;
            case "stop soft":
                if (this.farmingRun is { } run) run.StopAfterCurrent = true;
                return true;
            case "stop": this.pendingFarmingFinish = null; this.FinishFarmingRun("Stopped by user", false); return true;
            default: return false;
        }
    }

    private void StartFarmingRun()
    {
        this.SnapshotFarmingDutyReady();
        if (this.farmingRun is not null || !this.clientState.IsLoggedIn || this.playerState.ContentId == 0) return;
        if (this.condition[ConditionFlag.BoundByDuty] || !this.configuration.UseNavigation) return;
        if (this.FarmingGuardReason() is { } startGuard) { this.farmingRunStatus = startGuard; return; }
        if (this.MaintenanceNeedsReview) { this.farmingRunStatus = "Review the pending inventory maintenance before starting."; return; }
        this.configuration.FarmingRun ??= new();
        this.CancelFarmingTrip();
        this.ClearFarmingCollection();
        this.RefreshFarmingAutomaticPlan();
        if (this.farmingAutomaticComplete) { this.farmingRunStatus = "Automatic goal is already complete."; return; }
        if (!this.farmingAutomaticReady && this.configuration.FarmingRun.AutomaticGoal != "shared") { this.farmingRunStatus = this.farmingAutomaticDetail; return; }
        this.farmingAutomaticWaitingSince = DateTime.MinValue;
        this.farmingYokaiAttempts = 0;
        this.farmingBreak = new(); this.farmingBreakRequested = false; this.farmingZoneTeleportFailures.Clear(); this.farmingAlertedStaff.Clear(); this.farmingInviteKey = "";
        this.farmingRuntimeFailures = 0; this.farmingDeaths.Clear(); this.farmingRescueAttempts = 0; this.farmingReactionKey = ""; this.farmingRecoveryFate = "";
        if (this.configuration.FarmingRun.FinishTrackedCampaigns && !this.configuration.FateProgress.Any(p => p.IsTracked))
        { this.farmingRunStatus = "Track at least one campaign before starting this goal."; return; }
        if (this.configuration.FarmingRun.LevelsToGain > 0 && this.configuration.FarmingRun.Gearsets.Count > 0)
        { this.farmingRunStatus = "Choose either a level-gain goal or a gearset queue for this run."; return; }
        this.SetContinuousFateAutomationEnabled(true, "Farming run");
        if (!this.configuration.EnableContinuousFateAutomation) return;
        this.farmingRun = new(DateTime.UtcNow, this.playerState.ContentId, this.GetCurrentPlayerLevel());
        this.maintenanceExtractions = 0; this.maintenanceDue = true;
        this.configuration.ManagedFarmingRunWasActive = true;
        this.configuration.Save();
        this.farmingActionAfter = DateTime.UtcNow.AddSeconds(2);
        this.farmingRepairAttempts = 0;
        this.pendingFarmingFinish = null;
        this.farmingGearsetIndex = 0; this.farmingInitialGearsetChecked = false;
        this.farmingReactionEncounter = ""; this.farmingReactionHoldUntil = DateTime.MinValue;
        this.ResetFarmingTravel();
        this.farmingZone = this.clientState.TerritoryType;
        this.farmingZoneBaseline = 0;
        this.farmingZoneEmptySince = null;
        this.farmingRunStatus = "Run started.";
    }

    private void PauseFarmingRun()
    {
        this.CancelDutyReturn();
        if (this.farmingRun is not { IsPaused: false } run) return;
        run.SetPaused(true, DateTime.UtcNow);
        this.configuration.EnableContinuousFateAutomation = false;
        this.StopEverythingFromUi("Farming run paused");
        this.farmingRunStatus = "Paused; elapsed time is held.";
    }

    private void ResumeFarmingRun()
    {
        this.CancelDutyReturn();
        this.SnapshotFarmingDutyReady();
        if (this.farmingRun is not { IsPaused: true } run || run.CharacterId != this.playerState.ContentId) return;
        if (!this.clientState.IsLoggedIn || this.condition[ConditionFlag.BoundByDuty]
            || this.condition[ConditionFlag.BetweenAreas] || this.condition[ConditionFlag.BetweenAreas51]) return;
        if (this.FarmingGuardReason() is { } resumeGuard) { this.farmingRunStatus = resumeGuard; return; }
        if (this.MaintenanceNeedsReview) { this.farmingRunStatus = "Review the pending inventory maintenance before resuming."; return; }
        this.SetContinuousFateAutomationEnabled(true, "Resume farming run");
        this.farmingRepairAttempts = 0;
        if (this.configuration.EnableContinuousFateAutomation) run.SetPaused(false, DateTime.UtcNow);
    }

    private void FinishFarmingRun(string reason, bool performFinishAction = true)
    {
        if (this.farmingRun is not { } run) return;
        var now = DateTime.UtcNow;
        this.displayLastManagedRun = run;
        run.SetPaused(true, now);
        if (this.farmingBreak.Active) run.ExcludeIdleTime(this.farmingBreak.Finish(now, run.CompletedFates));
        this.farmingRun = null;
        this.configuration.ManagedFarmingRunWasActive = false;
        this.configuration.EnableContinuousFateAutomation = false;
        this.pendingFarmingFinish = null;
        try
        {
            var history = this.configuration.FarmingRun.History;
            history.Insert(0, new(run.StartedUtc, now, run.Elapsed(now).TotalSeconds, run.CompletedFates, reason));
            if (history.Count > 100) history.RemoveRange(100, history.Count - 100);
            this.configuration.Save();
        }
        finally { this.StopEverythingFromUi(reason); }
        // Never schedule a logout/close action if saving or stopping failed.
        this.pendingFarmingFinish = performFinishAction ? this.configuration.FarmingRun.FinishAction : null;
        this.farmingRunStatus = reason;
        this.ShowToast(reason, 5000);
    }
    private bool FarmingBusy => this.HasAnyActiveAutomationSession() || this.condition[ConditionFlag.InCombat]
        || this.condition[ConditionFlag.Casting];

    private void TickFarmingRun()
    {
        var now = DateTime.UtcNow;
        if (now - this.lastFarmingRunTick < TimeSpan.FromSeconds(1)) return;
        this.lastFarmingRunTick = now;
        this.UpdateSessionDisplay(now);
        if (this.pendingFarmingFinish is { } finish && !this.condition[ConditionFlag.InCombat]
            && !this.condition[ConditionFlag.Casting])
        {
            this.pendingFarmingFinish = null;
            foreach (var command in this.configuration.FarmingRun.PostRunCommands.Split('\n').Take(20))
                if (IsFarmingCommand(command)) this.TryExecuteGameCommand(command.Trim());
            if (finish == FarmingFinishAction.ReturnToInn)
            {
                if (!this.MovementAutomation.movementIpc.ExecuteLifestreamCommand("inn")) this.farmingRunStatus = "Run complete; Lifestream could not start the inn journey.";
            }
            else if (finish == FarmingFinishAction.CloseGame) System.Diagnostics.Process.GetCurrentProcess().Kill();
            else if (finish == FarmingFinishAction.ReturnHome) this.TryExecuteGameCommand("/return");
            else if (finish == FarmingFinishAction.Logout) this.TryExecuteGameCommand("/logout");
        }
        if (this.farmingRun is not { } run) return;
        if (run.CharacterId != this.playerState.ContentId)
        { this.FinishFarmingRun("Character changed; run stopped", false); return; }
        if (run.IsPaused) { this.ReleaseFarmingStrategies(); return; }
        if (this.FarmingGuardReason() is { } guard) { this.PauseFarmingRun(); this.farmingRunStatus = guard; return; }
        this.TickFarmingStrategies();
        this.TickFarmingAlerts();
        if (run.IsPaused) return;
        if (this.IsAutomationSafetyLockoutActive()) { if (!this.configuration.FarmingRun.ResumeAfterRecoverableFault) this.PauseFarmingRun(); this.farmingRunStatus = "Waiting for automation safety lockout to clear."; return; }
        if (this.condition[ConditionFlag.BoundByDuty]) { this.PauseForDuty(true); return; }
        if (this.maintenanceActive && this.TickInventoryMaintenance()) return;
        // A global stop must never be undone by the managed-run controller.
        if (!this.configuration.EnableContinuousFateAutomation)
        { this.CancelFarmingTravel(); this.CancelFarmingBreak(); this.ReleaseFarmingStrategies(); this.CancelFarmingTrip(); run.SetPaused(true, now); this.farmingRunStatus = "Paused by global stop."; return; }
        if (this.TickGemstoneCapTrade()) return;
        if (this.FarmingTravelPending)
        {
            if (run.StopAfterCurrent) this.FinishFarmingRun("Stopped during travel", false);
            else this.TickFarmingTravel(now);
            return;
        }
        this.TickFarmingReactionRules(now);
        if (this.farmingBreak.Active && this.TickFarmingBreak(now)) return;
        if (this.TickFarmingCollectionReward()) return;
        var settings = this.configuration.FarmingRun;
        this.RefreshFarmingAutomaticPlan();
        if (!this.farmingAutomaticReady)
        {
            this.farmingRunStatus = this.farmingAutomaticDetail;
            if (this.farmingAutomaticWaitingSince == DateTime.MinValue) this.farmingAutomaticWaitingSince = now;
            if (now - this.farmingAutomaticWaitingSince > TimeSpan.FromSeconds(25)) { this.PauseFarmingRun(); this.farmingRunStatus = this.farmingAutomaticDetail; }
            return;
        }
        this.farmingAutomaticWaitingSince = DateTime.MinValue;
        var reason = run.ReachedGoal(settings, now, this.GetCurrentPlayerLevel(), this.GetBicolorGemstoneCount(),
            settings.ItemGoalId == 0 ? 0 : ClientInterop.GetInventoryItemCount(settings.ItemGoalId));
        if (settings.FinishTrackedCampaigns)
        {
            var goals = this.configuration.FateProgress.Where(p => p.IsTracked).ToList();
            if (goals.Count > 0 && goals.All(p => p.Target > 0 && p.Current >= p.Target)) reason = "Tracked campaign goals complete";
        }
        if (this.farmingAutomaticComplete) reason = "Automatic farming goal complete";
        if (reason is not null) run.StopAfterCurrent = true;
        if (run.StopAfterCurrent)
        {
            if (!this.HasAnyActiveAutomationSession() && !this.condition[ConditionFlag.InCombat])
                this.FinishFarmingRun(reason ?? "Finished current FATE; run stopped");
            return;
        }
        this.farmingRunStatus = $"{run.CompletedFates} FATEs | {run.Elapsed(now):hh\\:mm\\:ss}";
        if (this.TickFarmingRecovery()) return;
        if (now < this.farmingActionAfter || this.condition[ConditionFlag.InCombat] || this.condition[ConditionFlag.Casting]) return;
        if (this.farmingTripNpc is not null) { this.TickFarmingTrip(); return; }
        if (this.TickFarmingGearsets()) return;
        if (this.HasAnyActiveAutomationSession()) return;
        if (this.TickInventoryMaintenance()) return;
        if (this.TickFarmingBreak(now)) return;
        if (this.TickFarmingYokaiPreparation()) return;
        if (this.TickFarmingSupplies()) return;
        if (this.HasPendingFarmingTrade() && this.GetBicolorGemstoneCount() >= Math.Clamp(settings.TradeThreshold, 1, 1500))
        {
            this.farmingTradeSpent = 0; this.farmingTradePurchased = 0; this.farmingVisitedTradeVendors.Clear();
            var vendor = settings.AutomaticVendor ? this.FindAutomaticFarmingVendor() : settings.GemstoneVendor;
            if (vendor is not null) { this.BeginFarmingTrip(vendor, false); return; }
            this.PauseFarmingRun(); this.farmingRunStatus = "No unlocked gemstone vendor can sell the remaining shopping list."; return;
        }
        this.TickFarmingZoneRotation(now);
    }

    private bool ManagedRunAllowsNewFate()
        => this.farmingRun is not { } run || (!run.IsPaused && !this.farmingBreak.Active && !run.StopAfterCurrent && !this.farmingCollectionRewardPending && this.farmingAutomaticReady && this.farmingTripNpc is null && !this.FarmingTravelPending
            && this.GetBicolorGemstoneCount() < BicolorGemstoneFarmingCap
            && !this.maintenanceActive && !this.MaintenanceNeedsReview
            && DateTime.UtcNow >= this.farmingActionAfter);

    private bool HasPendingFarmingTrade()
        => (this.configuration.FarmingRun.AutomaticVendor || this.configuration.FarmingRun.GemstoneVendor is not null)
            && this.configuration.FarmingRun.TradeOrders.Any(order => this.FarmingTradeNeed(order) > 0 && this.farmingShopCatalog.ContainsKey(order.ItemId));


    private bool ManagedRunAccepts(FateViewModel fate)
    {
        var reason = this.FarmingCandidateExclusion(fate);
        if (reason is not null) this.farmingSelectionSkips[fate.Name] = reason;
        return reason is null;
    }

    private unsafe bool TickFarmingGearsets()
    {
        var queue = this.configuration.FarmingRun.Gearsets;
        if (queue.Count == 0 || this.HasAnyActiveAutomationSession()) return false;
        var module = RaptureGearsetModule.Instance();
        if (module == null) return true;
        if (!this.farmingInitialGearsetChecked)
        {
            this.farmingInitialGearsetChecked = true;
            if (!this.configuration.FarmingRun.ApplyGearsetOnStart)
            {
                var current = queue.FindIndex(g => g.Number - 1 == module->CurrentGearsetIndex);
                if (current < 0) { this.PauseFarmingRun(); this.farmingRunStatus = "Current gearset is not in the queue; select Apply first gearset on start or add it."; return true; }
                this.farmingGearsetIndex = current;
            }
        }
        while (this.farmingGearsetIndex < queue.Count)
        {
            var entry = queue[this.farmingGearsetIndex];
            if (entry.Number is < 1 or > 100 || !module->IsValidGearset(entry.Number - 1))
            { this.FinishFarmingRun($"Invalid gearset {entry.Number}; run stopped", false); return true; }
            var gear = module->GetGearset(entry.Number - 1);
            if (gear == null) { this.FinishFarmingRun("Gearset is unavailable", false); return true; }
            var job = this.dataManager.GetExcelSheet<ClassJob>().GetRowOrDefault(gear->ClassJob);
            if (!job.HasValue || job.Value.Role == 0)
            { this.FinishFarmingRun($"Gearset {entry.Number} is not a combat job", false); return true; }
            var level = this.playerState.GetClassJobLevel(job.Value);
            if (level >= Math.Clamp(entry.LevelCap, 1, 100)) { this.farmingGearsetIndex++; continue; }
            if (module->CurrentGearsetIndex == entry.Number - 1 && this.objectTable.LocalPlayer?.ClassJob.RowId == gear->ClassJob) return false;
            if (this.IsMountedOrMounting()) { this.TryDismount(); this.farmingActionAfter = DateTime.UtcNow.AddSeconds(2); return true; }
            this.TryExecuteGameCommand($"/gearset change {entry.Number}");
            this.farmingActionAfter = DateTime.UtcNow.AddSeconds(8);
            this.farmingRunStatus = $"Switching to gearset {entry.Number}.";
            return true;
        }
        if (this.configuration.FarmingRun.KeepLastGearsetGrinding) return false;
        this.FinishFarmingRun("Gearset queue complete");
        return true;
    }

    private void TickFarmingZoneRotation(DateTime now)
    {
        var settings = this.configuration.FarmingRun;
        var zones = this.farmingAutomaticZones.Distinct().ToList();
        if (settings.KeepPartyZone && this.partyList.Length > 1) return;
        if (zones.Count == 0) zones.Add(this.clientState.TerritoryType);
        if (this.FarmingBusy || this.MovementAutomation.movementIpc.IsLifestreamBusy()) return;
        var current = this.clientState.TerritoryType;
        if (current != this.farmingZone)
        { this.farmingZone = current; this.farmingZoneBaseline = this.farmingRun!.CompletionsByZone.GetValueOrDefault(current); this.farmingZoneEmptySince = null; this.farmingVisitedInstances.Clear(); }
        var candidate = this.FindNextContinuousFateCandidate(now);
        if (candidate is not null) { this.farmingZoneEmptySince = null; this.farmingExhaustedZones.Remove(current); this.farmingVisitedInstances.Clear(); }
        else this.farmingZoneEmptySince ??= now;
        var quota = settings.FatesPerZone > 0
            && this.farmingRun!.CompletionsByZone.GetValueOrDefault(current) - this.farmingZoneBaseline >= settings.FatesPerZone;
        var remaining = FarmingIdlePolicy.EmptySecondsRemaining(this.farmingZoneEmptySince, now, settings.EmptyZoneSeconds);
        if (zones.Contains(current) && !quota && (!settings.SwapZonesWhenEmpty || this.farmingZoneEmptySince is null || remaining > 0))
        {
            if (candidate is null) this.farmingRunStatus = settings.SwapZonesWhenEmpty && zones.Count > 1
                ? $"Waiting for FATEs in {this.GetZoneName(current)}; switching in {remaining}s."
                : $"Waiting for FATEs in {this.GetZoneName(current)}; choose at least two zones and enable empty-zone switching to rotate.";
            return;
        }
        if (settings.KeepTwistOfFate && this.objectTable.LocalPlayer?.StatusList.Any(status => status.StatusId == 1288) == true)
        { this.farmingRunStatus = $"Waiting in {this.GetZoneName(current)} to preserve Twist of Fate."; return; }
        if (!quota && this.farmingZoneEmptySince is not null)
        {
            if (this.TryFarmingInstanceRotation(now)) return;
            this.farmingExhaustedZones.Add(current);
            if (this.TryFarmingWorldRotation(now, zones)) return;
        }
        var index = zones.IndexOf(current);
        for (var offset = 1; offset <= zones.Count; offset++)
        {
            var next = zones[(index + offset + zones.Count) % zones.Count];
            if (next == current || this.farmingZoneTeleportFailures.GetValueOrDefault(next) >= 3) continue;
            var hint = this.EnumerateAetheryteHints(next).OrderBy(h => h.GilCost).FirstOrDefault();
            if (hint is null) continue;
            if (this.TryTeleportToAetheryte(hint))
            {
                this.farmingZoneTeleportFailures.Remove(next);
                this.farmingActionAfter = now.AddSeconds(20);
                this.farmingRunStatus = $"{(quota ? "Zone quota reached" : "No eligible FATEs")}: travelling to {this.GetZoneName(next)} via {hint.Name}.";
                this.farmingZoneEmptySince = null; return;
            }
            this.farmingZoneTeleportFailures[next] = this.farmingZoneTeleportFailures.GetValueOrDefault(next) + 1;
            this.farmingActionAfter = now.AddSeconds(5);
            this.farmingRunStatus = $"Teleport to {this.GetZoneName(next)} was rejected ({this.farmingZoneTeleportFailures[next]}/3); waiting before retrying or choosing another zone.";
            return;
        }
        this.farmingActionAfter = now.AddSeconds(5);
        this.farmingRunStatus = "Waiting for FATEs; no other selected zone is currently reachable. Teleport failures reset after the next confirmed gold clear.";
    }
}
