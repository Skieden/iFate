using System.Text.Json;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private void TickCombatRuntimeDiagnostics()
    {
        var player = this.objectTable.LocalPlayer;
        var interaction = this.activeFateInteraction ?? this.transitRetaliation;
        var target = this.targetManager.Target as IBattleChara;
        var hud = this.GetHudOverlaySnapshot();
        var npc = interaction is null ? null : this.objectTable.FirstOrDefault(o => o.Address == interaction.NpcFateActionTargetAddress);
        var snapshot = new
        {
            TimestampUtc = DateTime.UtcNow, Version = this.buildVersion,
            HudProgress = new { hud.CharacterProgress, hud.RankProgress, hud.CompanionProgress },
            NpcInteraction = new { Blocker = this.npcInteractionBlocker, Name = npc?.Name.ToString(), EntityId = npc?.EntityId,
                DialogueHeld = interaction?.NpcDialogue.Active, DialogueOwner = interaction?.NpcDialogue.Owner, CompletedStarter = interaction?.CompletedStarterNpcId,
                Position = npc is null ? null : new { npc.Position.X, npc.Position.Y, npc.Position.Z }, Hitbox = npc?.HitboxRadius,
                NativeInRange = npc is not null && this.IsFateNpcInInteractRange(npc), PlayerReady = this.ReadyForFateNpc(),
                Attempts = interaction?.NpcOpening.Attempts, Result = interaction?.NpcOpening.LastResult,
                PathOwned = interaction?.NpcFateActionMoveActive },
            Fate = interaction?.FateName, Zone = this.clientState.TerritoryType,
            Running = this.configuration.EnableContinuousFateAutomation,
            Job = player?.ClassJob.RowId, Level = player?.Level,
            PlayerPosition = player is null ? null : new { player.Position.X, player.Position.Y, player.Position.Z },
            PlayerHp = player?.CurrentHp, InCombat = this.condition[ConditionFlag.InCombat], Casting = this.condition[ConditionFlag.Casting],
            Target = target?.Name.ToString(), TargetId = target?.GameObjectId, TargetHp = target?.CurrentHp,
            ForlornPriority = new
            {
                TargetId = interaction?.PriorityForlornId ?? 0, Radar = interaction?.CombatRadarSummary,
                Observed = this.objectTable.OfType<IBattleChara>().Where(o => o.Address != 0 && CombatPriorityPolicy.IsForlorn(o.NameId))
                    .Select(o => new { Name = o.Name.ToString(), o.NameId, o.GameObjectId, o.CurrentHp, o.IsTargetable,
                        FateId = ClientInterop.GetGameObjectFateId(o.Address), Hostile = IsHostileBattleNpcObject(o),
                        SelectedFate = interaction is not null && this.GetLiveFateByKey(interaction.FateKey) is { } fate && this.IsSelectedFateForlorn(o, fate),
                        Distance = player is null ? (float?)null : Vector3.Distance(player.Position, o.Position) }).ToArray(),
            },
            Distance = player is not null && target is not null ? (float?)Vector3.Distance(player.Position, target.Position) : null,
            AttackRange = this.ResolveSharedCombatMobilityRange(), NavReady = this.movementIpc.IsVnavmeshReady(),
            PathRunning = this.movementIpc.IsPathRunning(), PathCalculating = this.movementIpc.IsSimpleMovePathfindInProgress(),
            MovementOwned = interaction?.CombatMobilityMoveActive, Movement = interaction?.CombatMobilityDirective,
            RotationSolverHandoffArmed = interaction?.RotationSolverCombatActive, NextReportedAction = this.rotationSolverIpc.NextActionId,
            BossModStrategyDegraded = this.bossModDamageDegraded,
            BossModRuntime = this.bossModIpc.DescribeRuntime(),
            CombatRecovery = interaction is null ? null : new { Enabled = this.configuration.FarmingRun.AutoRecoverCombat,
                interaction.CombatRecovery.RetryAt, interaction.CombatRecovery.Blocked, interaction.CombatRecovery.Reason,
                Override = interaction.RecoveryEngineOverride?.ToString(),
                BossModFailures = interaction.CombatRecovery.Failures(RecoverableCombatProvider.BossMod),
                RsrFailures = interaction.CombatRecovery.Failures(RecoverableCombatProvider.RotationSolver) },
            RotationSolverRuntime = this.rotationSolverIpc.DescribeRuntimeState(),
            DamageOptimisation = new { Enabled = this.configuration.FarmingRun.OptimizeFateClearSpeed,
                JobPlanning = this.configuration.EnableJobAwareCombatPlanning, Plan = interaction?.JobCombatSummary, Request = interaction?.JobCombatRequest },
            Gathering = interaction is null ? null : new { interaction.Gathering.Total, interaction.Gathering.Engaged,
                interaction.Gathering.Unreachable, interaction.Gathering.Target, interaction.Gathering.Emergency, Phase = interaction.Gathering.Phase.ToString() },
            Companion = new { this.chocoboCompanion.Active, this.chocoboCompanion.CurrentCommand, this.chocoboCompanion.ActualStance, this.chocoboCompanion.StanceStatus, this.chocoboCompanion.Summary, this.chocoboCompanion.Duration, this.chocoboCompanion.Greens,
                this.configuration.ChocoboCompanion.Enabled, this.configuration.ChocoboCompanion.AutoSummon, this.configuration.ChocoboCompanion.AutoResummon,
                this.chocoboCompanion.Desired, this.chocoboCompanion.Pending, this.chocoboCompanion.BlockedReason, this.chocoboCompanion.LastSuccess },
            GemstoneTrade = new { Wallet = this.GetBicolorGemstoneCount(), Threshold = this.configuration.FarmingRun.TradeThreshold,
                Orders = this.configuration.FarmingRun.TradeOrders.Where(o => o.ItemId != 0).Select(o => new { o.ItemId, o.TargetQuantity }).ToArray(),
                CapTrip = this.farmingTripAtGemstoneCap, Returning = this.farmingTripReturning, Vendor = this.farmingTripNpc?.Name,
                ReturnZone = this.farmingTripReturnZone, Status = this.farmingRunStatus },
            LastNativeReward = this.nativeRewardObserver?.LastObservation,
            TextAdvance = new { Required = true, Available = this.textAdvance.Available, Controlled = this.textAdvance.Armed, this.textAdvance.Status,
                LastObservedState = this.textAdvance.State, this.textAdvance.BlockedBy, DialogueVisible = this.HasVisibleNpcDialogue(), Dialogues = this.DescribeNpcDialogues() },
            Collection = new { Stage = this.collectionStage, DialogueActive = this.collectionDialogue.Active, ItemsAccepted = this.collectionDialogue.ItemsAccepted, Npc = this.farmingCollectionNpc, Item = this.farmingCollectionItem, TurnInDue = this.collectionTurnInDue },
            ConfirmationPrompt = this.DescribeNpcConfirmation(),
            SessionFates = this.farmingRun?.CompletedFates ?? this.displayLegacySession?.CompletedFates ?? 0,
            ZoneRank = this.currentZoneRank, Status = this.routeActionStatus,
        };
        var directory = Path.Combine(this.pluginInterface.ConfigDirectory.FullName);

        try
        {
            var path = Path.Combine(directory, "combat-runtime.json");
            AtomicFile.WriteAllText(path, JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            this.pluginLog.Warning(ex, "Requested combat diagnostic export unavailable.");
        }
    }
}
