using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Types;
using Lumina.Excel.Sheets;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private DateTime lastJobCombatFailureUtc = DateTime.MinValue;

    private void ProcessJobCombatPlan(FateInteractionState interaction, IFate liveFate, CombatRadarSnapshot radar)
    {
        if (!this.configuration.EnableJobAwareCombatPlanning || !interaction.RotationSolverCombatActive) return;
        var player = this.objectTable.LocalPlayer;
        if (player is null || player.IsDead || this.IsMountedOrMounting()) return;
        var now = DateTime.UtcNow;
        var jobId = player.ClassJob.RowId;
        if (jobId == 0 || now - interaction.LastJobCombatPlanUtc < TimeSpan.FromMilliseconds(250)
            && interaction.DetectedCombatJobId == jobId) return;
        var job = player.ClassJob.Value;
        var role = (JobCombatRole)job.Role;
        var label = job.Abbreviation.ToString();
        if (interaction.DetectedCombatJobId != jobId)
        {
            interaction.JobCombatRequests.ForJob(jobId); interaction.DetectedCombatJobId = jobId;
            interaction.LastJobCombatHp = player.MaxHp > 0 ? (float)player.CurrentHp / player.MaxHp : 1;
            this.pluginLog.Information("Job combat planner detected {Job} (job {Id}), synced level {Level}, role {Role}.", label, jobId, player.Level, role);
        }
        var hp = player.MaxHp > 0 ? (float)player.CurrentHp / player.MaxHp : 1;
        var elapsed = (float)(now - interaction.LastJobCombatPlanUtc).TotalSeconds;
        var lossRate = elapsed is > 0 and < 3 ? Math.Max(0, (interaction.LastJobCombatHp - hp) / elapsed) : 0;
        interaction.LastJobCombatHp = hp; interaction.LastJobCombatPlanUtc = now;
        var focus = radar.Focus?.Target;
        var localId = player.GameObjectId;
        var incoming = radar.Contacts.Any(c => c.Target.IsCasting && c.Target.CastTargetObjectId == localId
            && c.Target.TotalCastTime - c.Target.CurrentCastTime <= 3);
        if (now - this.lastCombatHazardScanUtc > TimeSpan.FromMilliseconds(500))
            _ = this.ResolveSharedCombatHazard(player, radar.Contacts.Select(c => c.Target).ToArray());
        var area = this.activeCombatHazards.Any(h => h.RemainingSeconds <= 3 && this.GetCombatHazardOverlap(player.Position, h) > 0);
        var lowParty = 0;
        foreach (var member in this.partyList)
            if (member.GameObject is IBattleChara ally && ally.MaxHp > 0 && ally.CurrentHp > 0
                && (float)ally.CurrentHp / ally.MaxHp < .55f && Vector3.Distance(ally.Position, player.Position) < 30) lowParty++;
        var aroundFocus = focus is null ? 0 : radar.Contacts.Count(c => Vector3.Distance(c.Target.Position, focus.Position) <= 5 + c.Target.HitboxRadius);
        var aroundPlayer = radar.Contacts.Count(c => Vector3.Distance(c.Target.Position, player.Position) <= 5 + c.Target.HitboxRadius);
        var nearby = Math.Max(aroundFocus, aroundPlayer); // Covers player-centred tank/healer AoEs as well as target-centred attacks.
        var context = new JobCombatContext(jobId, label, player.Level, role, this.condition[ConditionFlag.InCombat],
            focus is not null, interaction.EngagedFateMobCount, nearby,
            this.ShouldUseTankCombatRoundup(interaction, radar.Contacts.Count), FateDisplayMath.IsBossObjectiveIcon(liveFate.GameData.ValueNullable?.Icon ?? 0),
            hp, focus is { MaxHp: > 0 } ? (float)focus.CurrentHp / focus.MaxHp : 0, lossRate, incoming, area, lowParty,
            this.configuration.FarmingRun.OptimizeFateClearSpeed,
            focus is not null && CombatPriorityPolicy.IsForlorn(focus.NameId),
            interaction.TargetLife.Observe(focus?.GameObjectId ?? 0, focus?.CurrentHp ?? 0, now));
        var intent = JobCombatPlanner.Plan(context);
        interaction.JobCombatSummary = $"{intent.Pattern}: {intent.Description}";
        if ((now >= this.farmingReactionHoldUntil || intent.Priority >= 75) && interaction.JobCombatRequests.CanRequest(intent, now) && intent.SpecialCommand is { } command)
        {
            if (this.rotationSolverIpc.TryRequestSpecial(command, intent.Duration))
            {
                interaction.JobCombatRequests.Accepted(intent, now);
                interaction.JobCombatRequest = $"Requested {command}: {intent.Description}";
                this.pluginLog.Information("Job combat requested {Command} for {Job}: {Reason}; HP={Hp:P0}, engaged={Engaged}, nearby={Nearby}.",
                    command, label, intent.Description, hp, context.EngagedMobs, nearby);
            }
            else if (now - this.lastJobCombatFailureUtc >= TimeSpan.FromSeconds(10))
            {
                this.lastJobCombatFailureUtc = now;
                this.pluginLog.Warning("Job combat could not request {Command}; Rotation Solver keeps its normal rotation active.", command);
            }
        }
    }

    private void DrawJobCombatPlan()
    {
        var player = this.objectTable.LocalPlayer;
        if (player is null || player.ClassJob.RowId == 0) return;
        var job = player.ClassJob.Value;
        Dalamud.Bindings.ImGui.ImGui.TextUnformatted($"Job: {job.Abbreviation} Lv.{player.Level} · {(JobCombatRole)job.Role}");
        var encounter = this.activeFateInteraction;
        if (encounter is null || !this.configuration.EnableJobAwareCombatPlanning) return;
        if (this.targetManager.Target is IBattleChara target)
            Dalamud.Bindings.ImGui.ImGui.TextWrapped($"Target: {target.Name} | HP {target.CurrentHp:N0}/{target.MaxHp:N0} | {Vector3.Distance(player.Position, target.Position):0.0}y | Range {this.ResolveSharedCombatMobilityRange():0.0}y + hitbox");
        Dalamud.Bindings.ImGui.ImGui.TextWrapped($"Navigation: {(this.movementIpc.IsVnavmeshReady() ? "ready" : "unavailable")} | {encounter.CombatMobilityDirective}");
        Dalamud.Bindings.ImGui.ImGui.TextWrapped($"Gathering: {encounter.Gathering.Engaged}/{encounter.Gathering.Total} eligible enemies engaged | {encounter.Gathering.Unreachable} unreachable | {(encounter.Gathering.Emergency ? "survival hold" : encounter.Gathering.Target != 0 ? "gathering" : "settled")}");
        if (encounter.DetectedCombatJobId == player.ClassJob.RowId && encounter.JobCombatSummary.Length > 0)
        {
            Dalamud.Bindings.ImGui.ImGui.TextWrapped(encounter.JobCombatSummary);
            if (Dalamud.Bindings.ImGui.ImGui.IsItemHovered() && encounter.JobCombatRequest.Length > 0)
                Dalamud.Bindings.ImGui.ImGui.SetTooltip(encounter.JobCombatRequest);
        }
        var actionId = this.rotationSolverIpc.NextActionId;
        Dalamud.Bindings.ImGui.ImGui.TextWrapped(this.rotationSolverIpc.LastExecutionSummary);
        if (actionId != 0)
        {
            var action = this.dataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRowOrDefault(actionId);
            if (action.HasValue) Dalamud.Bindings.ImGui.ImGui.TextUnformatted($"Next action (RSR): {action.Value.Name}");
        }
    }
}
