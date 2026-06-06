using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Dalamud.Memory;
using Dalamud.Utility;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using iFate.Services;
using iFate.Services.Persistence;
using iFate.Windows;
using static iFate.Windows.MainWindow;

namespace iFate.Services;

internal sealed class FateAutomationService
{
    private readonly Windows.MainWindow mainWindow;
    internal readonly FateInteractionContext fateContext;
    private readonly IObjectTable objectTable;
    private readonly IClientState clientState;
    private readonly ICondition condition;
    private readonly IPluginLog pluginLog;
    private readonly IPlayerState playerState;
    private readonly ITargetManager targetManager;
    private readonly Configuration configuration;
    private readonly CombatLearningStore combatLearningStore;
    private readonly CombatTelemetryStore combatTelemetryStore;
    private readonly ActivityJournal activityJournal;

    public FateAutomationService(ServiceContainer services)
    {
        this.mainWindow = services.GetRequiredService<Windows.MainWindow>();
        this.fateContext = services.GetRequiredService<FateInteractionContext>();
        this.objectTable = services.GetRequiredService<IObjectTable>();
        this.clientState = services.GetRequiredService<IClientState>();
        this.condition = services.GetRequiredService<ICondition>();
        this.pluginLog = services.GetRequiredService<IPluginLog>();
        this.playerState = services.GetRequiredService<IPlayerState>();
        this.targetManager = services.GetRequiredService<ITargetManager>();
        this.configuration = services.GetRequiredService<Configuration>();
        this.combatLearningStore = services.GetRequiredService<CombatLearningStore>();
        this.combatTelemetryStore = services.GetRequiredService<CombatTelemetryStore>();
        this.activityJournal = services.GetRequiredService<ActivityJournal>();
    }
    private static readonly Regex FateInteractionWhitespace = FateConstants.InteractionWhitespace;
    private static readonly Regex FateInteractionKeywordRegex = FateConstants.InteractionKeywordRegex;
    private static readonly string[] FatePromptPositiveTokens = FateConstants.PromptPositiveTokens;
    private static readonly string[] FatePromptNegativeTokens = FateConstants.PromptNegativeTokens;
    private static readonly string[] FateChoicePositiveTokens = FateConstants.ChoicePositiveTokens;
    private static readonly string[] FateChoiceNegativeTokens = FateConstants.ChoiceNegativeTokens;
    private const float FateInteractionReachDistance = FateConstants.InteractionReachDistance;
    private const float FateInteractionDestinationTolerance = FateConstants.InteractionDestinationTolerance;
    private const double FateInteractionActionCooldownSeconds = FateConstants.InteractionActionCooldownSeconds;
    private const double FateInteractionCompletionSeconds = FateConstants.InteractionCompletionSeconds;
    private const double FateInteractionIdleTimeoutSeconds = FateConstants.InteractionIdleTimeoutSeconds;
    private const double FateInteractionSessionTimeoutSeconds = FateConstants.InteractionSessionTimeoutSeconds;
    private const double FateInteractionMissingLiveFateGraceSeconds = FateConstants.InteractionMissingLiveFateGraceSeconds;
    private const double FateInteractionStaleDialogClearSeconds = FateConstants.InteractionStaleDialogClearSeconds;
    private const double FateLevelSyncRetrySeconds = FateConstants.LevelSyncRetrySeconds;
    private const int FateLevelSyncMaxAttempts = FateConstants.LevelSyncMaxAttempts;
    private const double FateInteractionLiveDebugIntervalSeconds = FateConstants.InteractionLiveDebugIntervalSeconds;
    private const double FateInteractionMissingDebugIntervalSeconds = FateConstants.InteractionMissingDebugIntervalSeconds;
    private const double FateCombatEngageRetrySeconds = 1d;
    private const float FateCombatEngageMaxDistance = 30f;
    private const double FateCombatRetargetCooldownSeconds = 2d;
    private const double FateCombatEngageMoveRetrySeconds = 1.25d;
    private const float FateCombatEngageMoveRefreshDistance = 4f;
    private const double FateCombatStuckWindowSeconds = 4d;
    private const float FateCombatStuckDistanceThreshold = 1.5f;

    private FateInteractionState? activeFateInteraction
    {
        get => this.fateContext.ActiveInteraction;
        set
        {
            if (value is null)
            {
                this.fateContext.Clear();
            }
            else
            {
                this.fateContext.Arm(value);
            }
        }
    }

    internal void ProcessFateInteractionAutomation()
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(10d, reportWarning: false);

        var interaction = this.activeFateInteraction;
        if (interaction is null)
        {
            return;
        }

        if (!this.mainWindow.ShouldRetainFateInteractionState())
        {
            this.fateContext.Clear();
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null || !this.clientState.IsLoggedIn || this.clientState.TerritoryType != interaction.TerritoryTypeRowId)
        {
            this.fateContext.Clear();
            return;
        }

        var now = DateTime.UtcNow;
        var liveFate = this.mainWindow.GetLiveFateByKey(interaction.FateKey);
        if (!this.mainWindow.EnsureActiveFateInteractionContext(interaction, localPlayer.Position, liveFate))
        {
            return;
        }

        this.mainWindow.ObserveActiveFateCombatLearning(interaction, liveFate, localPlayer.Position);
        this.mainWindow.RefreshCombatLearningDecision(interaction);

        if (interaction.BossModCombatActive || interaction.WrathComboCombatActive || interaction.RotationSolverCombatActive || interaction.NativeCombatActive)
        {
            this.mainWindow.ProcessActiveCombatSession(interaction, liveFate);
            return;
        }

        if (liveFate is null)
        {
            var missingSinceUtc = interaction.LastLiveFateUtc == DateTime.MinValue ? interaction.ArmedUtc : interaction.LastLiveFateUtc;
            var missingLiveFateSeconds = (now - missingSinceUtc).TotalSeconds;
            if (!this.condition[ConditionFlag.InCombat] && !this.IsAnyFateDialogOpen() && missingLiveFateSeconds >= FateInteractionMissingLiveFateGraceSeconds)
            {
                this.pluginLog?.Information("Cleared FATE interaction state for {FateName}; the FATE is no longer active.", interaction.FateName);
                this.fateContext.Clear();
                return;
            }

            if (missingLiveFateSeconds >= FateInteractionStaleDialogClearSeconds)
            {
                this.pluginLog?.Information("Cleared FATE interaction state for {FateName}; live FATE state did not return after {Seconds:0.0}s.", interaction.FateName, missingLiveFateSeconds);
                this.fateContext.Clear();
                return;
            }
        }

        var preferNpcInteraction = this.mainWindow.ShouldPreferNpcInteraction(
            interaction.FateKey,
            interaction.FateName,
            interaction.TerritoryTypeRowId,
            interaction.Destination);

        if (string.IsNullOrEmpty(interaction.ActiveModuleId))
        {
            var resolution = this.mainWindow.ResolveFateModule(interaction.FateKey, interaction.FateName, interaction.TerritoryTypeRowId, interaction.Destination);
            interaction.ActiveModuleId = resolution.ModuleId;
            interaction.Behavior = resolution.Hints.Behavior;
        }

        var isLevelSynced = this.playerState.IsLevelSynced;
        var inCombat = this.condition[ConditionFlag.InCombat];
        if (ShouldLogFateInteractionDebug(interaction, liveFate is not null, preferNpcInteraction, isLevelSynced, inCombat, now))
        {
            this.pluginLog?.Information("DEBUG: FATE {FateName} - Live={Live}, PreferNpc={PreferNpc}, Synced={Synced}, InCombat={InCombat}",
            interaction.FateName, liveFate != null, preferNpcInteraction, isLevelSynced, inCombat);
        }

        var sessionAgeSeconds = (now - interaction.ArmedUtc).TotalSeconds;
        if (sessionAgeSeconds >= FateInteractionSessionTimeoutSeconds)
        {
            this.pluginLog?.Information("FATE interaction timed out for {FateName} after {Seconds:0.0}s", interaction.FateName, sessionAgeSeconds);
            this.fateContext.Clear();
            return;
        }

        if (interaction.UiActionCount > 0
            && !this.IsAnyFateDialogOpen()
            && (now - interaction.LastActionUtc).TotalSeconds >= FateInteractionCompletionSeconds)
        {
            if (this.mainWindow.TryActivateConfiguredCombatEngine(interaction, liveFate, preferNpcInteraction))
            {
                return;
            }

            if (this.ShouldKeepFateInteractionArmed(interaction, liveFate, preferNpcInteraction))
            {
                this.mainWindow.SetRouteActionStatus($"Handled FATE interaction for {interaction.FateName}; waiting for level sync or combat handoff.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            }
            else
            {
                var fateName = interaction.FateName;
                this.fateContext.Clear();
                this.mainWindow.SetRouteActionStatus($"Handled FATE interaction for {fateName}.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
                return;
            }
        }

        if (interaction.WorldInteractionAttempts > 0
            && interaction.UiActionCount == 0
            && !this.IsAnyFateDialogOpen()
            && (now - interaction.LastActionUtc).TotalSeconds >= FateInteractionIdleTimeoutSeconds)
        {
            if (liveFate is not null && this.mainWindow.TryActivateConfiguredCombatEngine(interaction, liveFate, preferNpcInteraction))
            {
                return;
            }

            if (!this.ShouldKeepFateInteractionArmed(interaction, liveFate, preferNpcInteraction))
            {
                var fateName = interaction.FateName;
                this.fateContext.Clear();
                this.mainWindow.SetRouteActionStatus($"Arrived near {fateName}; no FATE prompt appeared.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                return;
            }
        }

        if (interaction.WorldInteractionAttempts == 0
            && interaction.UiActionCount == 0
            && !this.IsAnyFateDialogOpen()
            && !this.configuration.AutoInteractFateTargets
            && (!this.configuration.AutoLevelSyncAtFates || interaction.LevelSyncCompleted)
            && (now - interaction.ArmedUtc).TotalSeconds >= FateInteractionIdleTimeoutSeconds)
        {
            if (liveFate is not null && this.mainWindow.TryActivateConfiguredCombatEngine(interaction, liveFate, preferNpcInteraction))
            {
                return;
            }

            if (!this.ShouldKeepFateInteractionArmed(interaction, liveFate, preferNpcInteraction))
            {
                var fateName = interaction.FateName;
                this.fateContext.Clear();
                this.mainWindow.SetRouteActionStatus($"Arrived near {fateName}; no FATE prompt appeared.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                return;
            }
        }

        if (this.configuration.AutoLevelSyncAtFates
            && liveFate is not null
            && this.TryLevelSyncForActiveFate(localPlayer.Position, localPlayer.Level, liveFate))
        {
            return;
        }

        if (liveFate is not null
            && this.mainWindow.TryProcessNpcFateActionEngine(interaction, liveFate, localPlayer.Position, preferNpcInteraction))
        {
            return;
        }

        if (this.configuration.AutoAcceptFateDialogs && liveFate is not null)
        {
            if (this.TryHandleFateYesNoPrompt(localPlayer.Position)
                || this.TryHandleFateSelectStringPrompt(localPlayer.Position)
                || this.TryHandleFateSelectIconStringPrompt(localPlayer.Position)
                || this.TryHandleFateTalkPrompt(localPlayer.Position))
            {
                return;
            }
        }

        if (!this.configuration.AutoAcceptFateDialogs
            && !this.configuration.AutoInteractFateTargets
            && (!this.configuration.AutoLevelSyncAtFates || interaction.LevelSyncCompleted))
        {
            if (liveFate is not null && this.mainWindow.TryActivateConfiguredCombatEngine(interaction, liveFate, preferNpcInteraction))
            {
                return;
            }

            if (this.ShouldKeepFateInteractionArmed(interaction, liveFate, preferNpcInteraction))
            {
                this.mainWindow.SetRouteActionStatus($"Arrived near {interaction.FateName}; waiting for combat handoff.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                return;
            }

            var fateName = interaction.FateName;
            this.fateContext.Clear();
            this.mainWindow.SetRouteActionStatus($"Handled arrival automation for {fateName}.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
            return;
        }

        if (this.configuration.AutoInteractFateTargets && liveFate is not null)
        {
            _ = this.TryInteractWithNearbyFateTarget(localPlayer.Position, liveFate, preferNpcInteraction);
        }

        if (liveFate is not null)
        {
            if (!this.ShouldDeferCombatTargetingForNpcInteraction(interaction, preferNpcInteraction))
            {
                _ = this.TryPrimeFateBattleTargetAndAttack(interaction, liveFate, localPlayer.Position);
            }

            _ = this.mainWindow.TryActivateConfiguredCombatEngine(interaction, liveFate, preferNpcInteraction);
        }
    }

    private bool ShouldDeferCombatTargetingForNpcInteraction(FateInteractionState interaction, bool preferNpcInteraction)
    {
        if (!preferNpcInteraction || !this.configuration.AutoInteractFateTargets)
        {
            return false;
        }

        if (interaction.WorldInteractionAttempts > 0 || interaction.UiActionCount > 0)
        {
            return false;
        }

        if (interaction.NpcFateActionMoveActive)
        {
            return true;
        }

        if (interaction.LastNpcFateActionTargetUtc != DateTime.MinValue
            && (DateTime.UtcNow - interaction.LastNpcFateActionTargetUtc).TotalSeconds < MainWindow.NpcFateActionTargetLostGraceSeconds)
        {
            return true;
        }

        return this.configuration.NpcFateActionEngine == NpcFateActionEngineKind.LocateWalkInteract;
    }

    private bool TryPrimeFateBattleTargetAndAttack(FateInteractionState interaction, IFate liveFate, Vector3 playerPosition)
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        var nearbyTargets = this.mainWindow.GetNearbyFateBattleTargets(liveFate, playerPosition);
        var target = this.SelectBestEngageTarget(interaction, nearbyTargets, playerPosition);
        if (target is null)
        {
            return false;
        }

        if (this.targetManager.Target?.Address != target.Address)
        {
            try
            {
                this.targetManager.Target = target;
            }
            catch
            {
                // Best effort only.
            }
        }

        if (this.condition[ConditionFlag.InCombat] || this.condition[ConditionFlag.Casting])
        {
            return true;
        }

        if ((DateTime.UtcNow - interaction.LastCombatEngageAttemptUtc).TotalSeconds < FateCombatEngageRetrySeconds)
        {
            return true;
        }

        var distanceToTarget = Vector3.Distance(playerPosition, target.Position);
        if (distanceToTarget > FateCombatEngageMaxDistance)
        {
            this.TryMoveToCombatEngageTarget(interaction, target, distanceToTarget);
            this.ObserveCombatEngageStuckState(interaction, playerPosition, target.Position);
            return true;
        }

        interaction.LastCombatEngageAttemptUtc = DateTime.UtcNow;
        this.mainWindow.SetRouteActionStatus(
            $"Target locked on {target.Name}; handing off to combat engine.",
            new Vector4(0.44f, 0.86f, 0.58f, 1f));
        this.ObserveCombatEngageStuckState(interaction, playerPosition, target.Position);
        return true;
    }

    private void TryMoveToCombatEngageTarget(FateInteractionState interaction, IBattleChara target, float distanceToTarget)
    {
        if (this.condition[ConditionFlag.InCombat]
            || this.condition[ConditionFlag.Casting]
            || this.mainWindow.IsMountedOrMounting()
            || this.mainWindow.IsInFlight()
            || this.mainWindow.IsDiving())
        {
            return;
        }

        var now = DateTime.UtcNow;
        var destination = target.Position;
        var destinationChanged = Vector3.DistanceSquared(interaction.LastCombatEngageMoveDestination, destination)
            > FateCombatEngageMoveRefreshDistance * FateCombatEngageMoveRefreshDistance;

        if (this.mainWindow.movementIpc.IsPathRunning() || this.mainWindow.movementIpc.IsSimpleMovePathfindInProgress())
        {
            if (destinationChanged)
            {
                this.mainWindow.EnsureStopMovement("MainWindow.FateInteractions.TryMoveToCombatEngageTarget (retarget)");
                interaction.CombatEngageMoveActive = false;
            }
            else
            {
                interaction.CombatEngageMoveActive = true;
                return;
            }
        }

        if (!destinationChanged
            && (now - interaction.LastCombatEngageMoveAttemptUtc).TotalSeconds < FateCombatEngageMoveRetrySeconds)
        {
            return;
        }

        interaction.LastCombatEngageMoveAttemptUtc = now;
        if (!this.mainWindow.movementIpc.PathfindAndMoveTo(destination, flying: false))
        {
            interaction.CombatEngageMoveActive = false;
            return;
        }

        interaction.CombatEngageMoveActive = true;
        interaction.LastCombatEngageMoveDestination = destination;
        this.mainWindow.SetRouteActionStatus(
            $"Closing to engage {target.Name} ({distanceToTarget:0}y).",
            new Vector4(0.84f, 0.76f, 0.50f, 1f));
    }

    private void ObserveCombatEngageStuckState(FateInteractionState interaction, Vector3 playerPosition, Vector3 targetPosition)
    {
        if (this.condition[ConditionFlag.InCombat]
            || this.condition[ConditionFlag.Casting]
            || this.mainWindow.IsMountedOrMounting()
            || this.mainWindow.IsInFlight()
            || this.mainWindow.IsDiving())
        {
            interaction.LastCombatEngagePlayerPosition = playerPosition;
            interaction.LastCombatEngageProgressUtc = DateTime.UtcNow;
            return;
        }

        var now = DateTime.UtcNow;
        if (interaction.LastCombatEngageProgressUtc == DateTime.MinValue)
        {
            interaction.LastCombatEngagePlayerPosition = playerPosition;
            interaction.LastCombatEngageProgressUtc = now;
            return;
        }

        var movedDistance = Vector3.Distance(interaction.LastCombatEngagePlayerPosition, playerPosition);
        if (movedDistance >= FateCombatStuckDistanceThreshold)
        {
            interaction.LastCombatEngagePlayerPosition = playerPosition;
            interaction.LastCombatEngageProgressUtc = now;
            return;
        }

        if ((now - interaction.LastCombatEngageProgressUtc).TotalSeconds < FateCombatStuckWindowSeconds)
        {
            return;
        }

        interaction.LastCombatEngageProgressUtc = now;
        interaction.LastCombatEngageTargetAddress = IntPtr.Zero;
        this.mainWindow.EnsureStopMovement("MainWindow.FateInteractions.ObserveCombatEngageStuckState");
        this.mainWindow.SetRouteActionStatus(
            $"Combat engage looked stuck at {interaction.FateName}; resetting target and movement.",
            new Vector4(0.95f, 0.78f, 0.34f, 1f));
        this.pluginLog?.Warning(
            "Combat engage watchdog recovered a stuck state for {FateName}; player={PlayerPos}, target={TargetPos}",
            interaction.FateName,
            playerPosition,
            targetPosition);
    }

    private IBattleChara? SelectBestEngageTarget(FateInteractionState interaction, IReadOnlyList<IBattleChara> nearbyTargets, Vector3 playerPosition)
    {
        if (nearbyTargets.Count == 0)
        {
            return null;
        }

        var now = DateTime.UtcNow;
        var localPlayerId = this.objectTable.LocalPlayer?.GameObjectId ?? 0;
        var stickyTarget = interaction.LastCombatEngageTargetAddress != IntPtr.Zero
            ? nearbyTargets.FirstOrDefault(candidate => candidate.Address == interaction.LastCombatEngageTargetAddress)
            : null;
        if (stickyTarget is not null
            && (now - interaction.LastCombatTargetSwitchUtc).TotalSeconds < FateCombatRetargetCooldownSeconds)
        {
            return stickyTarget;
        }

        var best = nearbyTargets
            .Select(candidate =>
            {
                var distance = Vector3.Distance(playerPosition, candidate.Position);
                var score = distance;
                if (this.targetManager.Target?.Address == candidate.Address)
                {
                    score -= 4f;
                }

                if (stickyTarget is not null && stickyTarget.Address == candidate.Address)
                {
                    score -= 3f;
                }

                if (localPlayerId != 0 && (candidate.TargetObjectId == localPlayerId || candidate.CastTargetObjectId == localPlayerId))
                {
                    score -= 6f;
                }

                return new { Candidate = candidate, Score = score };
            })
            .OrderBy(entry => entry.Score)
            .ThenByDescending(entry => entry.Candidate.MaxHp)
            .First();

        if (interaction.LastCombatEngageTargetAddress != best.Candidate.Address)
        {
            interaction.LastCombatTargetSwitchUtc = now;
            interaction.LastCombatEngageTargetAddress = best.Candidate.Address;
        }

        return best.Candidate;
    }

    private bool ShouldKeepFateInteractionArmed(FateInteractionState interaction, IFate? liveFate, bool preferNpcInteraction)
    {
        if (liveFate is null)
        {
            return false;
        }

        if (interaction.BossModCombatActive || interaction.WrathComboCombatActive || interaction.RotationSolverCombatActive || interaction.NativeCombatActive)
        {
            return false;
        }

        if (this.configuration.AutoLevelSyncAtFates
            && !interaction.LevelSyncCompleted
            && interaction.LevelSyncAttempts < FateLevelSyncMaxAttempts)
        {
            return true;
        }

        if (preferNpcInteraction
            && this.configuration.AutoInteractFateTargets)
        {
            if (interaction.WorldInteractionAttempts == 0 || interaction.NpcFateActionMoveActive)
            {
                return true;
            }

            if (interaction.LastNpcFateActionTargetUtc != DateTime.MinValue
                && (DateTime.UtcNow - interaction.LastNpcFateActionTargetUtc).TotalSeconds < NpcFateActionTargetLostGraceSeconds)
            {
                return true;
            }
        }

        return this.configuration.CombatEngine != CombatEngineKind.Manual
            && interaction.Behavior is FateBehaviorType.GenericCombat or FateBehaviorType.BossCombat or FateBehaviorType.DefenseObjective;
    }

    internal bool BeginFateInteractionAutomation(MovementAutomationService.ActiveArrivalState arrival)
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        if (this.mainWindow.IsAutomationSafetyLockoutActive())
        {
            this.activeFateInteraction = null;
            return false;
        }

        if (!this.mainWindow.ShouldRetainFateInteractionState())
        {
            this.activeFateInteraction = null;
            return false;
        }

        var liveFate = this.mainWindow.GetLiveFateByKey(arrival.FateKey);
        if (liveFate is null)
        {
            this.activeFateInteraction = null;
            return false;
        }

        this.activeFateInteraction = new FateInteractionState
        {
            FateKey = arrival.FateKey,
            FateName = arrival.FateName,
            TerritoryTypeRowId = arrival.TerritoryTypeRowId,
            Destination = arrival.Destination,
            Keywords = BuildFateInteractionKeywords(arrival.FateName),
            ArmedUtc = DateTime.UtcNow,
            LastLiveFateUtc = DateTime.UtcNow,
            LastActionUtc = DateTime.MinValue,
            Behavior = this.mainWindow.ResolveFateModule(arrival.FateKey, arrival.FateName, arrival.TerritoryTypeRowId, arrival.Destination).Hints.Behavior,
        };

        this.mainWindow.RefreshCombatLearningDecision(this.activeFateInteraction);

        this.pluginLog?.Information("Armed FATE interaction for {FateName} at {Utc}", this.activeFateInteraction.FateName, DateTime.UtcNow);

        // Attempt an immediate forced combat handoff on arrival to avoid adaptive learning gates
        // blocking user-intended engine activation. This tries once and logs diagnostics.
        try
        {
            var preferNpcInteraction = this.mainWindow.ShouldPreferNpcInteraction(arrival.FateKey, arrival.FateName, arrival.TerritoryTypeRowId, arrival.Destination);
            if (this.configuration.CombatEngine != CombatEngineKind.Manual && liveFate is not null)
            {
                _ = this.mainWindow.TryActivateConfiguredCombatEngine(this.activeFateInteraction, liveFate, preferNpcInteraction, force: true);
            }
        }
        catch
        {
            // Best-effort: never throw from arrival handling
        }

        return true;
    }

    private bool TryLevelSyncForActiveFate(Vector3 playerPosition, int playerLevel, IFate? liveFate = null)
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        var interaction = this.activeFateInteraction;
        if (interaction is null)
        {
            return false;
        }

        liveFate ??= this.mainWindow.GetLiveFateByKey(interaction.FateKey);
        if (liveFate is null)
        {
            return false;
        }

        var isSynced = this.playerState.IsLevelSynced || playerLevel <= liveFate.MaxLevel;
        if (isSynced)
        {
            if (!interaction.LevelSyncCompleted)
            {
                interaction.LevelSyncCompleted = true;
                this.pluginLog?.Information(
                    "Level sync confirmed for {FateName}; playerLevel={PlayerLevel}, maxLevel={MaxLevel}, isLevelSynced={IsLevelSynced}",
                    interaction.FateName,
                    playerLevel,
                    liveFate.MaxLevel,
                    this.playerState.IsLevelSynced);
            }

            return false;
        }

        if (interaction.LevelSyncCompleted || interaction.LevelSyncAttempts >= FateLevelSyncMaxAttempts)
        {
            return false;
        }

        var distanceToCenter = Vector2.Distance(playerPosition.ToVector2(), liveFate.Position.ToVector2());
        var activationDistance = Math.Max(MovementAutomationService.FateArrivalDistance, liveFate.Radius + 2f);
        if (distanceToCenter > activationDistance)
        {
            return false;
        }

        if ((DateTime.UtcNow - interaction.LastLevelSyncAttemptUtc).TotalSeconds < FateLevelSyncRetrySeconds)
        {
            return false;
        }

        interaction.LevelSyncAttempts++;
        interaction.LastLevelSyncAttemptUtc = DateTime.UtcNow;

        if (this.mainWindow.TryExecuteGameCommand("/levelsync on"))
        {
            this.pluginLog?.Information(
                "Issued /levelsync on for {FateName}; playerLevel={PlayerLevel}, maxLevel={MaxLevel}, attempt={Attempt}",
                interaction.FateName,
                playerLevel,
                liveFate.MaxLevel,
                interaction.LevelSyncAttempts);
        }
        else
        {
            this.pluginLog?.Warning(
                "Failed to issue /levelsync for {FateName}; playerLevel={PlayerLevel}, maxLevel={MaxLevel}, attempt={Attempt}",
                interaction.FateName,
                playerLevel,
                liveFate.MaxLevel,
                interaction.LevelSyncAttempts);
        }

        this.mainWindow.SetRouteActionStatus($"Waiting for level sync for {interaction.FateName}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        return true; // We performed an action (or tried to), yield until next frame to check status
    }

    internal bool TryHandleFateYesNoPrompt(Vector3 playerPosition)
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        var interaction = this.activeFateInteraction;
        if (interaction is null
            || !CanIssueFateInteractionUiAction(interaction)
            || !this.TryGetReadyAddon("SelectYesno", out var addonAddr))
        {
            return false;
        }

        var prompt = AddonInterop.ReadYesNoPrompt(addonAddr);
        if (string.IsNullOrWhiteSpace(prompt))
        {
            return false;
        }

        var contextConfirmed = this.IsFateInteractionContextConfirmed(interaction, playerPosition);
        if (!ShouldAcceptFatePrompt(interaction, prompt, contextConfirmed))
        {
            return false;
        }

        AddonInterop.FireCallbackInt(addonAddr, 0);
        this.RecordFateInteractionUiAction($"Accepted FATE confirmation for {interaction.FateName}.");
        return true;
    }

    internal bool TryHandleFateSelectStringPrompt(Vector3 playerPosition)
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        var interaction = this.activeFateInteraction;
        if (interaction is null
            || !CanIssueFateInteractionUiAction(interaction)
            || !this.TryGetReadyAddon("SelectString", out var addonAddr))
        {
            return false;
        }

        var prompt = AddonInterop.ReadAddonString(addonAddr, 2);
        var choices = AddonInterop.ReadSelectStringChoices(addonAddr);
        if (choices.Count == 0)
        {
            return false;
        }

        var contextConfirmed = this.IsFateInteractionContextConfirmed(interaction, playerPosition);
        var choiceIndex = ChooseFateChoice(interaction, prompt, choices, contextConfirmed);
        if (!choiceIndex.HasValue)
        {
            return false;
        }

        AddonInterop.FireCallbackInt(addonAddr, choiceIndex.Value);
        this.RecordFateInteractionUiAction($"Selected FATE option for {interaction.FateName}.");
        return true;
    }

    internal bool TryHandleFateSelectIconStringPrompt(Vector3 playerPosition)
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        var interaction = this.activeFateInteraction;
        if (interaction is null
            || !CanIssueFateInteractionUiAction(interaction)
            || !this.TryGetReadyAddon("SelectIconString", out var addonAddr))
        {
            return false;
        }

        var prompt = AddonInterop.ReadAddonString(addonAddr, 3);
        var choices = AddonInterop.ReadSelectIconStringChoices(addonAddr);
        if (choices.Count == 0)
        {
            return false;
        }

        var contextConfirmed = this.IsFateInteractionContextConfirmed(interaction, playerPosition);
        var choiceIndex = ChooseFateChoice(interaction, prompt, choices, contextConfirmed);
        if (!choiceIndex.HasValue)
        {
            return false;
        }

        AddonInterop.FireCallbackInt(addonAddr, choiceIndex.Value);
        this.RecordFateInteractionUiAction($"Selected icon choice for {interaction.FateName}.");
        return true;
    }

    internal bool TryHandleFateTalkPrompt(Vector3 playerPosition)
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        var interaction = this.activeFateInteraction;
        if (interaction is null
            || !CanIssueFateInteractionUiAction(interaction)
            || !this.TryGetReadyAddon("Talk", out var addonAddr))
        {
            return false;
        }

        if (!this.IsFateInteractionContextConfirmed(interaction, playerPosition))
        {
            return false;
        }

        AddonInterop.ClickTalkAddon(addonAddr);
        this.RecordFateInteractionUiAction($"Advanced FATE dialogue for {interaction.FateName}.");
        return true;
    }

    internal bool TryInteractWithNearbyFateTarget(Vector3 playerPosition, IFate liveFate, bool preferNpcInteraction)
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        var interaction = this.activeFateInteraction;
        if (interaction is null || !preferNpcInteraction)
        {
            return false;
        }

        if ((DateTime.UtcNow - interaction.LastActionUtc).TotalSeconds < FateInteractionActionCooldownSeconds)
        {
            return false;
        }

        if (this.condition[ConditionFlag.InCombat] || this.IsAnyFateDialogOpen())
        {
            return false;
        }

        if (!this.mainWindow.IsPlayerWithinActiveFateBounds(playerPosition, liveFate, interaction.Destination))
        {
            return false;
        }

        if (Vector2.Distance(playerPosition.ToVector2(), interaction.Destination.ToVector2()) > FateInteractionDestinationTolerance)
        {
            return false;
        }

        var candidate = this.GetPreferredFateInteractionTarget(playerPosition, interaction.Destination);
        if (candidate is null)
        {
            return false;
        }

        return this.mainWindow.TryOpenObjectInteraction(candidate, interaction);
    }

    private IGameObject? GetPreferredFateInteractionTarget(Vector3 playerPosition, Vector3 destination)
    {
        var currentTarget = this.targetManager.Target;
        if (this.IsValidFateInteractionTarget(currentTarget, playerPosition, destination))
        {
            return currentTarget;
        }

        return this.objectTable
            .Where(candidate => this.IsValidFateInteractionTarget(candidate, playerPosition, destination))
            .OrderBy(candidate => Vector3.Distance(playerPosition, candidate!.Position) + (0.35f * Vector3.Distance(destination, candidate.Position)))
            .ThenBy(candidate => candidate!.Name.ToString(), StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private bool IsValidFateInteractionTarget(IGameObject? candidate, Vector3 playerPosition, Vector3 destination)
    {
        if (candidate is null || candidate.Address == IntPtr.Zero || !candidate.IsTargetable)
        {
            return false;
        }

        var kindName = candidate.ObjectKind.ToString();
        if (!kindName.Contains("Event", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (Vector3.Distance(playerPosition, candidate.Position) > FateInteractionReachDistance)
        {
            return false;
        }

        if (Vector2.Distance(candidate.Position.ToVector2(), destination.ToVector2()) > FateInteractionDestinationTolerance)
        {
            return false;
        }

        return true;
    }

    internal unsafe bool TryOpenObjectInteraction(IGameObject candidate, FateInteractionState interaction)
    {
        var targetSystem = TargetSystem.Instance();
        if (targetSystem == null)
        {
            return false;
        }

        interaction.LastNpcFateActionTargetUtc = DateTime.UtcNow;
        interaction.NpcFateActionTargetAddress = candidate.Address;
        interaction.NpcFateActionTargetName = candidate.Name.ToString();
        interaction.NpcFateActionTargetPosition = candidate.Position;

        this.mainWindow.ResetNpcFateActionState(interaction, stopMovement: true, clearTarget: false);
        this.TrySetInteractionTarget(candidate);

        targetSystem->OpenObjectInteraction((GameObject*)candidate.Address);
        interaction.WorldInteractionAttempts++;
        interaction.LastActionUtc = DateTime.UtcNow;
        this.pluginLog?.Information("Opened interaction with {TargetName} for {FateName}", candidate.Name, interaction.FateName);
        this.mainWindow.SetRouteActionStatus($"Interacting with {candidate.Name} for {interaction.FateName}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        return true;
    }

    internal bool TrySetInteractionTarget(IGameObject candidate)
    {
        if (candidate.Address == IntPtr.Zero)
        {
            return false;
        }

        if (this.targetManager.Target?.Address == candidate.Address)
        {
            return true;
        }

        try
        {
            this.targetManager.Target = candidate;
            return this.targetManager.Target?.Address == candidate.Address;
        }
        catch
        {
            return false;
        }
    }

    internal void ClearTrackedFateInteractionTarget(IntPtr trackedAddress)
    {
        if (trackedAddress == IntPtr.Zero)
        {
            return;
        }

        var currentTarget = this.targetManager.Target;
        if (currentTarget is null || currentTarget.Address != trackedAddress)
        {
            return;
        }

        var kindName = currentTarget.ObjectKind.ToString();
        if (!kindName.Contains("Event", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        this.targetManager.Target = null;
    }

    internal bool IsAnyFateDialogOpen()
    {
        if (this.TryGetReadyAddon("SelectYesno", out var addr) && AddonInterop.IsAddonFullyLoadedAndReady(addr)) return true;
        if (this.TryGetReadyAddon("SelectString", out addr) && AddonInterop.IsAddonFullyLoadedAndReady(addr)) return true;
        if (this.TryGetReadyAddon("SelectIconString", out addr) && AddonInterop.IsAddonFullyLoadedAndReady(addr)) return true;
        if (this.TryGetReadyAddon("Talk", out addr) && AddonInterop.IsAddonFullyLoadedAndReady(addr)) return true;
        return false;
    }

    private static string? ReadYesNoPrompt(IntPtr addonAddr)
        => AddonInterop.ReadYesNoPrompt(addonAddr);

    private void RecordFateInteractionUiAction(string status)
    {
        var interaction = this.activeFateInteraction;
        if (interaction is null)
        {
            return;
        }

        interaction.UiActionCount++;
        interaction.LastActionUtc = DateTime.UtcNow;
        this.pluginLog?.Information(status);
        this.mainWindow.SetRouteActionStatus(status, new Vector4(0.44f, 0.86f, 0.58f, 1f));
    }

    private static bool CanIssueFateInteractionUiAction(FateInteractionState interaction)
        => (DateTime.UtcNow - interaction.LastActionUtc).TotalSeconds >= FateInteractionActionCooldownSeconds;

    private bool IsFateInteractionContextConfirmed(FateInteractionState interaction, Vector3 playerPosition)
    {
        return interaction.WorldInteractionAttempts > 0
            || interaction.UiActionCount > 0
            || this.IsValidFateInteractionTarget(this.targetManager.Target, playerPosition, interaction.Destination);
    }

    private static bool ShouldAcceptFatePrompt(FateInteractionState interaction, string prompt, bool contextConfirmed)
    {
        if (ContainsAny(prompt, FatePromptNegativeTokens))
        {
            return false;
        }

        if (contextConfirmed)
        {
            return true;
        }

        return IsFatePromptRelevant(interaction, prompt);
    }

    private static int? ChooseFateChoice(FateInteractionState interaction, string? prompt, IReadOnlyList<string> choices, bool contextConfirmed)
    {
        var promptRelevant = IsFatePromptRelevant(interaction, prompt);
        if (!contextConfirmed && !promptRelevant)
        {
            return null;
        }

        var bestIndex = -1;
        var bestScore = int.MinValue;
        var viableIndices = new List<int>();

        for (var index = 0; index < choices.Count; index++)
        {
            var choice = choices[index];
            if (string.IsNullOrWhiteSpace(choice) || ContainsAny(choice, FateChoiceNegativeTokens))
            {
                continue;
            }

            viableIndices.Add(index);

            var score = 0;
            if (ContainsAny(choice, FateChoicePositiveTokens))
            {
                score += 80;
            }

            if (ContainsFateKeyword(choice, interaction.Keywords))
            {
                score += 35;
            }

            if (promptRelevant)
            {
                score += 15;
            }

            if (contextConfirmed)
            {
                score += 10;
            }

            if (choice.Equals("Yes", StringComparison.OrdinalIgnoreCase) || choice.StartsWith("Yes", StringComparison.OrdinalIgnoreCase))
            {
                score += 25;
            }

            if (bestIndex < 0 || score > bestScore)
            {
                bestIndex = index;
                bestScore = score;
            }
        }

        if (bestIndex >= 0 && bestScore >= (contextConfirmed ? 10 : 35))
        {
            return bestIndex;
        }

        if (contextConfirmed && viableIndices.Count == 1)
        {
            return viableIndices[0];
        }

        if (contextConfirmed && viableIndices.Count == 2)
        {
            var proceedIndex = viableIndices.FirstOrDefault(index => choices[index].Contains("proceed", StringComparison.OrdinalIgnoreCase));
            if (proceedIndex >= 0)
            {
                return proceedIndex;
            }
        }

        if (choices.Count == 1 && viableIndices.Count == 1 && promptRelevant)
        {
            return viableIndices[0];
        }

        return null;
    }

    private static bool IsFatePromptRelevant(FateInteractionState interaction, string? prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt))
        {
            return false;
        }

        return ContainsAny(prompt, FatePromptPositiveTokens) || ContainsFateKeyword(prompt, interaction.Keywords);
    }

    private static bool ShouldLogFateInteractionDebug(FateInteractionState interaction, bool live, bool preferNpcInteraction, bool isLevelSynced, bool inCombat, DateTime now)
    {
        var stateChanged = interaction.LastDebugLive != live
            || interaction.LastDebugPreferNpc != preferNpcInteraction
            || interaction.LastDebugSynced != isLevelSynced
            || interaction.LastDebugInCombat != inCombat;
        var intervalSeconds = live ? FateInteractionLiveDebugIntervalSeconds : FateInteractionMissingDebugIntervalSeconds;
        if (!stateChanged && (now - interaction.LastDebugLogUtc).TotalSeconds < intervalSeconds)
        {
            return false;
        }

        interaction.LastDebugLogUtc = now;
        interaction.LastDebugLive = live;
        interaction.LastDebugPreferNpc = preferNpcInteraction;
        interaction.LastDebugSynced = isLevelSynced;
        interaction.LastDebugInCombat = inCombat;
        return true;
    }

    private static bool ContainsAny(string text, IReadOnlyList<string> tokens)
    {
        foreach (var token in tokens)
        {
            if (text.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsFateKeyword(string text, IReadOnlyList<string> keywords)
    {
        foreach (var keyword in keywords)
        {
            if (text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string[] BuildFateInteractionKeywords(string fateName)
    {
        return FateInteractionKeywordRegex.Matches(fateName)
            .Select(match => match.Value)
            .Where(value => value.Length >= 4)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private bool TryGetReadyAddon(string addonName, out IntPtr addonAddress)
    {
        var addonPtr = this.mainWindow.gameGui.GetAddonByName(addonName, 1);
        addonAddress = addonPtr.Address;
        if (addonAddress == IntPtr.Zero)
        {
            return false;
        }

        return AddonInterop.IsAddonFullyLoadedAndReady(addonAddress);
    }

    private static string? ReadAddonString(IntPtr addonAddress, int index)
        => AddonInterop.ReadAddonString(addonAddress, index);

    private static List<string> ReadSelectStringChoices(IntPtr addonAddress)
        => AddonInterop.ReadSelectStringChoices(addonAddress);

    private static List<string> ReadSelectIconStringChoices(IntPtr addonAddress)
        => AddonInterop.ReadSelectIconStringChoices(addonAddress);

    private static string? NormalizeAddonText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return FateInteractionWhitespace.Replace(value, " ").Trim();
    }

    private static void ClickTalkAddon(IntPtr addonAddress)
        => AddonInterop.ClickTalkAddon(addonAddress);
}


