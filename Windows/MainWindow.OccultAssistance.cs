using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using iFate.Services;
using Lumina.Excel.Sheets;
using NativeObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
namespace iFate.Windows;
public sealed partial class MainWindow
{
    private enum OccultAssistStage { Idle, Crystal, SwitchJob, UseBuff, VerifyBuff, Coffer, Restore }
    private OccultAssistStage occultAssistStage;
    private bool occultAssistActive, occultOwnsPath, occultInteracted;
    private ulong occultAssistCharacter, occultAssistObject;
    private uint occultAssistZone;
    private byte occultOriginalJob, occultExpectedJob, occultPreviousJob;
    private bool occultJobOwned;
    private Vector3 occultAssistDestination;
    private DateTime occultAssistAfter, occultStageDeadline, occultBuffRetryAfter;
    private readonly Dictionary<ulong, DateTime> occultCofferRetry = [];
    private readonly Queue<OccultBuffTask> occultBuffTasks = new();
    private Dictionary<uint, float> occultBuffBefore = [];
    private string occultAssistStatus = "Assistance stopped. Enable options and start inside Occult Crescent.";
    private int occultCoffersOpened;

    private Dictionary<uint, float> OccultStatusTimes() => this.objectTable.LocalPlayer?.StatusList
        .GroupBy(s => s.StatusId).ToDictionary(g => g.Key, g => g.Max(s => s.RemainingTime)) ?? [];
    private void StopOccultPath()
    {
        if (this.occultOwnsPath && this.MovementAutomation.activeRoute is null && this.activeFateInteraction is null)
            this.MovementAutomation.movementIpc.StopPath();
        this.occultOwnsPath = false;
    }
    private void SetOccultStage(OccultAssistStage stage, int timeout = 15)
    { this.occultAssistStage = stage; this.occultStageDeadline = DateTime.UtcNow.AddSeconds(timeout); this.occultAssistAfter = DateTime.MinValue; }
    private void StopOccultAssistance(string reason)
    {
        this.occultAssistActive = false; this.StopOccultPath();
        if (this.occultAssistObject != 0) this.occultCofferRetry[this.occultAssistObject] = DateTime.UtcNow.AddMinutes(2);
        this.occultAssistObject = 0; this.occultBuffTasks.Clear();
        this.occultAssistStatus = reason;
        if (this.occultJobOwned) this.SetOccultStage(OccultAssistStage.Restore, 120);
        else this.occultAssistStage = OccultAssistStage.Idle;
    }
    private void StartOccultAssistance()
    {
        if (!OccultAssistPolicy.InSupportedZone(this.clientState.TerritoryType) || this.objectTable.LocalPlayer is null
            || this.condition[ConditionFlag.InCombat] || this.HasAnyActiveAutomationSession()
            || this.configuration.EnableContinuousFateAutomation || this.farmingRun is not null || this.occultJobOwned
            || this.MovementAutomation.movementIpc.IsPathRunning() || this.MovementAutomation.movementIpc.IsSimpleMovePathfindInProgress())
        { this.occultAssistStatus = "Enter Occult Crescent out of combat, stop other automation and finish pending job restoration before starting assistance."; return; }
        this.occultAssistCharacter = this.playerState.ContentId; this.occultAssistZone = this.clientState.TerritoryType;
        this.occultAssistActive = true; this.occultAssistStage = OccultAssistStage.Idle;
        this.occultAssistStatus = "Assistance running; waiting for an eligible crystal or nearby coffer.";
    }
    private unsafe void TickOccultAssistance()
    {
        if (!this.occultJobOwned && this.configuration.FarmingRun.OccultJobRecovery is { } recovery
            && this.clientState.IsLoggedIn && this.playerState.ContentId == recovery.Character
            && this.clientState.TerritoryType == recovery.Territory)
        {
            this.occultJobOwned = true; this.occultOriginalJob = recovery.Original; this.occultExpectedJob = recovery.Requested;
            this.occultPreviousJob = recovery.Previous; this.occultAssistCharacter = recovery.Character; this.occultAssistZone = recovery.Territory;
            this.SetOccultStage(OccultAssistStage.Restore, 120); this.occultAssistStatus = "Recovering the phantom job from an interrupted buff refresh.";
        }
        if (!this.occultAssistActive && this.occultAssistStage != OccultAssistStage.Restore) return;
        var now = DateTime.UtcNow; var player = this.objectTable.LocalPlayer;
        if (!this.clientState.IsLoggedIn || !OccultAssistPolicy.InSupportedZone(this.clientState.TerritoryType)
            || this.clientState.TerritoryType != this.occultAssistZone || this.playerState.ContentId != this.occultAssistCharacter)
        { this.StopOccultPath(); this.occultAssistActive = false; this.occultJobOwned = false; this.occultAssistStage = OccultAssistStage.Idle; this.occultAssistStatus = "Left the character/instance; assistance stopped."; return; }
        if (this.condition[ConditionFlag.BetweenAreas] || this.condition[ConditionFlag.BetweenAreas51])
        { this.StopOccultAssistance("Zoning interrupted assistance; waiting to restore the phantom job."); return; }
        var content = PublicContentOccultCrescent.GetInstance();
        if (content == null || !content->StateLoaded || player is null) return;
        var current = content->State.CurrentSupportJob;
        if (this.occultJobOwned && current != this.occultExpectedJob && current != this.occultOriginalJob
            && !(this.occultAssistStage is OccultAssistStage.SwitchJob or OccultAssistStage.Restore && current == this.occultPreviousJob))
        { this.ClearOccultJobRecovery(); this.StopOccultAssistance("Phantom job changed manually; preserved your selection."); return; }
        if (this.occultAssistStage == OccultAssistStage.Restore)
        {
            if (current == this.occultOriginalJob)
            { this.ClearOccultJobRecovery(); this.occultAssistStage = OccultAssistStage.Idle; this.occultBuffRetryAfter = now.AddSeconds(60); this.occultAssistStatus += " Original phantom job restored."; return; }
            if (now > this.occultStageDeadline)
            { this.occultAssistActive = false; this.occultAssistStage = OccultAssistStage.Idle; this.occultAssistStatus = "Could not restore the original phantom job. Use Restore original job below."; return; }
            if (this.condition[ConditionFlag.InCombat] || this.condition[ConditionFlag.Casting] || this.condition[ConditionFlag.Occupied] || player.IsDead
                || this.HasAnyActiveAutomationSession() || this.farmingRun is { IsPaused: false }
                || this.GetExternalFarmingOwner().Length != 0 || now < this.occultAssistAfter) return;
            this.occultAssistAfter = now.AddSeconds(2);
            var restoreAgent = AgentMKDSupportJobList.Instance();
            if (restoreAgent != null) restoreAgent->ChangeSupportJob(this.occultOriginalJob);
            return;
        }
        if (player.IsDead || this.condition[ConditionFlag.InCombat] || this.IsAutomationSafetyLockoutActive()
            || this.HasAnyActiveAutomationSession() || this.configuration.EnableContinuousFateAutomation
            || this.farmingRun is not null || this.GetExternalFarmingOwner().Length != 0)
        { this.StopOccultAssistance("Another activity interrupted assistance; restoring the phantom job when possible."); return; }
        if (this.occultAssistStage != OccultAssistStage.Idle && now > this.occultStageDeadline)
        { this.StopOccultAssistance("Assistance step timed out; stopping and restoring the phantom job."); return; }
        if (this.condition[ConditionFlag.Casting] || now < this.occultAssistAfter) return;
        this.occultAssistAfter = now.AddMilliseconds(500);
        var settings = this.configuration.FarmingRun;
        if (!settings.OccultBuffUpkeep && !settings.OccultCollectCoffers)
        { this.StopOccultAssistance("All assistance options are disabled."); return; }
        if (this.occultAssistStage == OccultAssistStage.Idle)
        {
            if (this.condition[ConditionFlag.Occupied] || this.MovementAutomation.movementIpc.IsPathRunning()
                || this.MovementAutomation.movementIpc.IsSimpleMovePathfindInProgress()) return;
            if (settings.OccultBuffUpkeep && now >= this.occultBuffRetryAfter)
            {
                var levels = content->State.SupportJobLevels.ToArray();
                var tasks = OccultAssistPolicy.Plan(levels, this.OccultStatusTimes(), settings.OccultBuffRefreshSeconds);
                var crystal = this.objectTable.Where(o => o.BaseId == 2007457).OrderBy(o => Vector3.Distance(player.Position, o.Position)).FirstOrDefault();
                if (tasks.Count > 0 && crystal is not null && Vector3.Distance(player.Position, crystal.Position) <= Math.Clamp(settings.OccultDetourMeters, 3, 40))
                {
                    this.occultBuffTasks.Clear(); foreach (var task in tasks) this.occultBuffTasks.Enqueue(task);
                    this.occultOriginalJob = current; this.occultExpectedJob = current; this.occultAssistDestination = crystal.Position;
                    this.occultAssistStatus = "Approaching a knowledge crystal to refresh unlocked buffs.";
                    this.SetOccultStage(OccultAssistStage.Crystal, 30); return;
                }
            }
            if (settings.OccultCollectCoffers)
            {
                var coffer = this.objectTable.Where(o => o.ObjectKind == ObjectKind.Treasure && o.IsTargetable
                    && (!this.occultCofferRetry.TryGetValue(o.GameObjectId, out var retry) || now >= retry))
                    .OrderBy(o => Vector3.Distance(player.Position, o.Position)).FirstOrDefault();
                if (coffer is not null && Vector3.Distance(player.Position, coffer.Position) <= Math.Clamp(settings.OccultDetourMeters, 3, 40))
                { this.occultAssistObject = coffer.GameObjectId; this.occultAssistDestination = coffer.Position; this.occultInteracted = false; this.occultAssistStatus = "Opening a nearby coffer."; this.SetOccultStage(OccultAssistStage.Coffer, 30); }
            }
            return;
        }
        if (this.occultAssistStage is OccultAssistStage.Crystal or OccultAssistStage.Coffer)
        {
            var target = this.occultAssistStage == OccultAssistStage.Coffer
                ? this.objectTable.FirstOrDefault(o => o.GameObjectId == this.occultAssistObject)
                : this.objectTable.FirstOrDefault(o => o.BaseId == 2007457 && Vector3.Distance(o.Position, this.occultAssistDestination) < 2);
            if (target is null || this.occultAssistStage == OccultAssistStage.Coffer && !target.IsTargetable)
            {
                if (this.occultAssistStage == OccultAssistStage.Coffer && this.occultInteracted) this.occultCoffersOpened++;
                this.StopOccultPath(); this.occultCofferRetry[this.occultAssistObject] = now.AddMinutes(2);
                this.occultAssistObject = 0; this.occultAssistStage = OccultAssistStage.Idle; return;
            }
            this.occultAssistDestination = target.Position;
            if (Vector3.Distance(player.Position, target.Position) > 3f)
            {
                if (!this.configuration.UseNavigation || !this.MovementAutomation.movementIpc.IsVnavmeshReady())
                { this.StopOccultAssistance("Navigation is unavailable; assistance stopped."); return; }
                if (!this.MovementAutomation.movementIpc.IsPathRunning() && !this.MovementAutomation.movementIpc.IsSimpleMovePathfindInProgress())
                    this.occultOwnsPath = this.MovementAutomation.movementIpc.PathfindAndMoveTo(target.Position, false);
                return;
            }
            this.StopOccultPath();
            if (this.IsMountedOrMounting()) { this.TryDismount(); return; }
            if (this.occultAssistStage == OccultAssistStage.Crystal) { this.SetOccultStage(OccultAssistStage.SwitchJob); return; }
            var targetSystem = TargetSystem.Instance();
            if (targetSystem != null) { targetSystem->InteractWithObject((NativeObject*)target.Address); this.occultInteracted = true; }
            return;
        }
        if (Vector3.Distance(player.Position, this.occultAssistDestination) > 4f)
        { this.StopOccultAssistance("Moved away from the knowledge crystal; restoring phantom job."); return; }
        if (this.occultBuffTasks.Count == 0) { this.SetOccultStage(OccultAssistStage.Restore); return; }
        var work = this.occultBuffTasks.Peek();
        if (this.occultAssistStage == OccultAssistStage.SwitchJob)
        {
            if (current == work.Job) { this.occultPreviousJob = current; this.SetOccultStage(OccultAssistStage.UseBuff); return; }
            var agent = AgentMKDSupportJobList.Instance(); if (agent == null) return;
            this.occultPreviousJob = current; this.occultExpectedJob = work.Job; this.occultJobOwned = true;
            if (this.configuration.FarmingRun.OccultJobRecovery is not { } saved || saved.Requested != work.Job)
            {
                this.configuration.FarmingRun.OccultJobRecovery = new() { Character = this.occultAssistCharacter,
                    Territory = this.occultAssistZone, Original = this.occultOriginalJob, Requested = work.Job, Previous = current };
                this.configuration.Save();
            }
            agent->ChangeSupportJob(work.Job); this.occultAssistAfter = now.AddSeconds(2); return;
        }
        if (this.occultAssistStage == OccultAssistStage.UseBuff)
        {
            if (current != work.Job) { this.ClearOccultJobRecovery(); this.StopOccultAssistance("Preserved your manually changed phantom job."); return; }
            var manager = ActionManager.Instance();
            if (manager == null || manager->GetActionStatus(ActionType.Action, work.Action) != 0) return;
            this.occultBuffBefore = this.OccultStatusTimes();
            if (manager->UseAction(ActionType.Action, work.Action)) this.SetOccultStage(OccultAssistStage.VerifyBuff, 10);
            return;
        }
        if (this.occultAssistStage == OccultAssistStage.VerifyBuff && OccultAssistPolicy.BuffConfirmed(work, this.occultBuffBefore, this.OccultStatusTimes()))
        {
            this.occultBuffTasks.Dequeue();
            this.occultAssistStatus = "Buff status changes confirmed.";
            this.SetOccultStage(this.occultBuffTasks.Count == 0 ? OccultAssistStage.Restore : OccultAssistStage.SwitchJob);
        }
    }
    private void ClearOccultJobRecovery()
    {
        this.occultJobOwned = false;
        if (this.configuration.FarmingRun.OccultJobRecovery is null) return;
        this.configuration.FarmingRun.OccultJobRecovery = null; this.configuration.Save();
    }

    private void DrawOccultAssistance()
    {
        var settings = this.configuration.FarmingRun; var changed = false;
        var buffs = settings.OccultBuffUpkeep; if (ImGui.Checkbox("Refresh unlocked crystal buffs", ref buffs)) { settings.OccultBuffUpkeep = buffs; changed = true; }
        var coffers = settings.OccultCollectCoffers; if (ImGui.Checkbox("Collect nearby treasure coffers", ref coffers)) { settings.OccultCollectCoffers = coffers; changed = true; }
        var seconds = settings.OccultBuffRefreshSeconds; if (ImGui.SliderInt("Refresh buffs below seconds", ref seconds, 30, 600)) { settings.OccultBuffRefreshSeconds = seconds; changed = true; }
        var range = settings.OccultDetourMeters; if (ImGui.SliderInt("Maximum detour metres", ref range, 3, 40)) { settings.OccultDetourMeters = range; changed = true; }
        ImGui.TextWrapped(this.occultAssistStatus);
        ImGui.TextUnformatted($"Coffers opened this load: {this.occultCoffersOpened}");
        if (this.occultAssistActive) { if (ImGui.Button("Stop Occult assistance")) this.StopOccultAssistance("Stopped by user."); }
        else
        {
            if (ImGui.Button("Start Occult assistance")) this.StartOccultAssistance();
            if (this.occultJobOwned && ImGui.Button($"Restore original phantom job ({this.occultOriginalJob})")) this.SetOccultStage(OccultAssistStage.Restore, 120);
        }
        ImGui.TextWrapped("Explicit-start assistance inside Occult Crescent. Uses unlocked phantom jobs only; verifies applied buffs and restores the original job. Combat, zoning, another controller or global stop interrupts it. No automatic restart after reload.");
        ImGui.Separator();
        if (changed) this.configuration.Save();
    }
}
