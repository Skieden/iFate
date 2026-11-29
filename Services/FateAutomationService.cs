using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Memory;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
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
    private readonly ActivityJournal activityJournal;

    public FateAutomationService(
        Windows.MainWindow mainWindow,
        FateInteractionContext fateContext,
        IObjectTable objectTable,
        IClientState clientState,
        ICondition condition,
        IPluginLog pluginLog,
        IPlayerState playerState,
        ITargetManager targetManager,
        Configuration configuration,
        CombatLearningStore combatLearningStore,
        ActivityJournal activityJournal)
    {
        this.mainWindow = mainWindow;
        this.fateContext = fateContext;
        this.objectTable = objectTable;
        this.clientState = clientState;
        this.condition = condition;
        this.pluginLog = pluginLog;
        this.playerState = playerState;
        this.targetManager = targetManager;
        this.configuration = configuration;
        this.combatLearningStore = combatLearningStore;
        this.activityJournal = activityJournal;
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
        // Dialogue precedes participation/bounds recovery: confirming an NPC can start the FATE
        // before the client reports participation, while Talk is still closing.
        if (this.TryProcessOwnedNpcDialogue(interaction, liveFate, localPlayer.Position)) return;
        var forlornPriority = liveFate is not null && this.mainWindow.RefreshForlornPriority(interaction, liveFate);
        if (!forlornPriority && liveFate is not null && this.mainWindow.TryProcessManagedCollection(interaction, liveFate)) return;
        if (!this.mainWindow.EnsureActiveFateInteractionContext(interaction, localPlayer.Position, liveFate))
        {
            return;
        }

        this.mainWindow.ObserveActiveFateCombatLearning(interaction, liveFate, localPlayer.Position);
        this.mainWindow.RefreshCombatLearningDecision(interaction);

        // Recheck the game's actual state, including after sync drops mid-encounter.
        // Preparing NPC-started FATEs must be allowed to start before they offer level sync.
        if (liveFate is not null && liveFate.StartTimeEpoch != 0)
        {
            var syncReady = this.mainWindow.IsFateSyncConfirmed(liveFate);
            if (!syncReady)
            {
                interaction.LevelSyncCompleted = false;
                _ = this.TryLevelSyncForActiveFate(localPlayer.Position, localPlayer.Level, liveFate);
                // Never drop an engaged fight while the sync request is in flight: keep defending.
                if (this.condition[ConditionFlag.InCombat] && (interaction.BossModCombatActive || interaction.WrathComboCombatActive
                    || interaction.RotationSolverCombatActive || interaction.NativeCombatActive))
                {
                    this.mainWindow.ProcessActiveCombatSession(interaction, liveFate);
                    return;
                }
                this.mainWindow.SetRouteActionStatus($"Waiting for confirmed level sync at {interaction.FateName}.", new Vector4(.95f, .82f, .42f, 1));
                return;
            }
            interaction.LevelSyncCompleted = true;
        }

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

        var preferNpcInteraction = !forlornPriority && this.mainWindow.ShouldPreferNpcInteraction(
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
            interaction.FateName, liveFate is not null, preferNpcInteraction, isLevelSynced, inCombat);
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

        if (!forlornPriority && liveFate is not null
            && this.mainWindow.TryProcessNpcFateActionEngine(interaction, liveFate, localPlayer.Position))
        {
            return;
        }

        if (!ReferenceEquals(this.activeFateInteraction, interaction)) return;

        if (this.configuration.AutoAcceptFateDialogs && liveFate is not null)
        {
            if (this.TryHandleFateSelectStringPrompt(localPlayer.Position)
                || this.TryHandleFateYesNoPrompt(localPlayer.Position)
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

        if (!forlornPriority && this.configuration.AutoInteractFateTargets && liveFate is not null)
        {
            _ = this.TryInteractWithNearbyFateTarget(localPlayer.Position, liveFate);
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
        if (liveFate.Progress >= 100 || !this.mainWindow.IsFateSyncConfirmed(liveFate)) return false;
        var radar = this.mainWindow.BuildCombatRadarSnapshot(interaction, liveFate, playerPosition);
        if (radar.Focus is not { } focus) return false;
        if (!this.mainWindow.NativeCombat.TrySetNativeCombatTarget(focus.Target)
            || this.targetManager.Target?.GameObjectId != focus.Target.GameObjectId)
        {
            this.mainWindow.SetRouteActionStatus("Hard-target assignment unconfirmed; engagement paused.", new Vector4(.95f, .78f, .34f, 1));
            return false;
        }
        // Acquisition and pursuit run before combat starts, independently of backend activation.
        this.mainWindow.ProcessSharedCombatMobility(interaction, liveFate, this.configuration.CombatEngine, radar: radar);
        return true;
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
            && !interaction.LevelSyncCompleted)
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

        return this.mainWindow.TryEnsureFateSync(interaction, liveFate);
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
        if (!(contextConfirmed && interaction.NpcOpening.OwnsDialogue(DateTime.UtcNow)) && !ShouldAcceptFatePrompt(interaction, prompt, contextConfirmed))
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
        var choiceIndex = contextConfirmed && (interaction.NpcOpening.OwnsDialogue(DateTime.UtcNow) || interaction.NpcDialogue.Active) ? 0 : ChooseFateChoice(interaction, prompt, choices, contextConfirmed);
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

    private bool TryProcessOwnedNpcDialogue(FateInteractionState state, IFate? live, Vector3 playerPosition)
    {
        if (live is null) return false;
        var visible = this.IsAnyFateDialogOpen();
        var target = this.targetManager.Target;
        if (!state.NpcDialogue.Active && visible && target is not null
            && !this.mainWindow.FarmingManuallyPaused && this.mainWindow.IsFateInteractionNpc(target, live)
            && this.mainWindow.IsFateNpcInInteractRange(target)
            && state.Behavior != FateBehaviorType.CollectionObjective)
        {
            // Reload/manual opening may leave a legitimate native starter dialogue already open.
            state.NpcDialogue.Begin(target.GameObjectId, DateTime.UtcNow);
            this.mainWindow.RememberFateNpc(state, target);
            state.NpcFateActionTargetAddress = target.Address;
            state.NpcFateActionTargetName = target.Name.ToString();
            state.NpcFateActionTargetPosition = target.Position;
        }
        if (!state.NpcDialogue.Active) return false;
        if (visible && target is not null && target.GameObjectId != state.NpcDialogue.Owner)
        { this.mainWindow.AbortFateNpcDialogue(state, "NPC dialogue target changed; paused without advancing unrelated dialogue."); return true; }
        var step = state.NpcDialogue.Observe(visible, DateTime.UtcNow);
        if (step == NpcDialogueStep.Complete)
        { this.mainWindow.FinishFateNpcDialogue(state); return true; }
        if (step == NpcDialogueStep.TimedOut)
        { this.mainWindow.AbortFateNpcDialogue(state, "Owned NPC dialogue did not finish within 30 seconds; paused for review."); return true; }
        this.mainWindow.StopAnyCombatSession(state, null, clearInteraction: false);
        if (this.mainWindow.FarmingManuallyPaused && !state.NpcDialogueManualContinuation) return true;
        if ((!this.configuration.AutoAcceptFateDialogs && !state.NpcDialogueManualContinuation) || !CanIssueFateInteractionUiAction(state)) return true;
        if (!this.mainWindow.AcquireFateTextAdvance(state) || !this.mainWindow.VerifyNpcTextAdvance()) return true;
        _ = this.TryHandleFateSelectStringPrompt(playerPosition) || this.TryHandleFateYesNoPrompt(playerPosition)
            || this.TryHandleFateSelectIconStringPrompt(playerPosition) || this.TryHandleFateTalkPrompt(playerPosition);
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

        if (!this.mainWindow.VerifyNpcTextAdvance()) return true;
        AddonInterop.ClickTalkAddon(addonAddr);
        this.RecordFateInteractionUiAction($"Advanced FATE dialogue for {interaction.FateName}.");
        return true;
    }

    internal bool TryInteractWithNearbyFateTarget(Vector3 playerPosition, IFate liveFate)
    {
        using var scope = this.mainWindow.ProfileRuntimeFunction(reportWarning: false);

        var interaction = this.activeFateInteraction;
        if (interaction is null || !this.configuration.AutoInteractFateTargets)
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

        var candidate = liveFate.State != Dalamud.Game.ClientState.Fates.FateState.Running
            ? this.mainWindow.ResolveFateStarterNpc(liveFate) : this.GetPreferredFateInteractionTarget(playerPosition, interaction.Destination, liveFate);
        if (candidate is null)
        {
            return false;
        }

        return this.mainWindow.TryOpenObjectInteraction(candidate, interaction);
    }

    private IGameObject? GetPreferredFateInteractionTarget(Vector3 playerPosition, Vector3 destination, IFate liveFate)
    {
        var currentTarget = this.targetManager.Target;
        if (this.IsValidFateInteractionTarget(currentTarget, playerPosition, destination, liveFate))
        {
            return currentTarget;
        }

        return this.objectTable
            .Where(candidate => this.IsValidFateInteractionTarget(candidate, playerPosition, destination, liveFate))
            .OrderBy(candidate => Vector3.Distance(playerPosition, candidate!.Position) + (0.35f * Vector3.Distance(destination, candidate.Position)))
            .ThenBy(candidate => candidate!.Name.ToString(), StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private bool IsValidFateInteractionTarget(IGameObject? candidate, Vector3 playerPosition, Vector3 destination, IFate liveFate)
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

        // Only this FATE's starter/objective NPCs; nearby unrelated event NPCs and objects are never touched.
        return this.mainWindow.IsFateInteractionNpc(candidate, liveFate);
    }

    internal unsafe bool TryOpenObjectInteraction(IGameObject candidate, FateInteractionState interaction)
    {
        if (candidate.GameObjectId == interaction.CompletedStarterNpcId
            && this.mainWindow.GetLiveFateByKey(interaction.FateKey)?.State == Dalamud.Game.ClientState.Fates.FateState.Running) return false;
        if (interaction.NpcOpening.LastResult != 0 && this.mainWindow.GetLiveFateByKey(interaction.FateKey)?.State == Dalamud.Game.ClientState.Fates.FateState.Running) return false;
        if (interaction.NpcOpening.Attempts >= 3)
        {
            this.mainWindow.StopFateNpcAfterFailures();
            return false;
        }

        interaction.LastNpcFateActionTargetUtc = DateTime.UtcNow;
        interaction.NpcFateActionTargetAddress = candidate.Address;
        interaction.NpcFateActionTargetName = candidate.Name.ToString();
        interaction.NpcFateActionTargetPosition = candidate.Position;

        this.mainWindow.ResetNpcFateActionState(interaction, stopMovement: true, clearTarget: false);
        if (!this.mainWindow.TryInteractWithFateNpc(candidate, interaction, interaction.NpcOpening)) return false;
        this.mainWindow.RememberFateNpc(interaction, candidate);
        interaction.NpcDialogue.Begin(candidate.GameObjectId, DateTime.UtcNow);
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
        var interaction = this.activeFateInteraction;
        if (interaction is null)
        {
            return false;
        }

        if (this.TryGetReadyAddon("SelectYesno", out var addr)
            && AddonInterop.IsAddonFullyLoadedAndReady(addr)
            && IsFatePromptRelevant(interaction, AddonInterop.ReadYesNoPrompt(addr)))
        {
            return true;
        }

        if (this.TryGetReadyAddon("SelectString", out addr)
            && AddonInterop.IsAddonFullyLoadedAndReady(addr)
            && AddonInterop.ReadSelectStringChoices(addr).Any(choice => ContainsFateKeyword(choice, interaction.Keywords)))
        {
            return true;
        }

        if (this.TryGetReadyAddon("SelectIconString", out addr)
            && AddonInterop.IsAddonFullyLoadedAndReady(addr)
            && AddonInterop.ReadSelectIconStringChoices(addr).Any(choice => ContainsFateKeyword(choice, interaction.Keywords)))
        {
            return true;
        }

        if (this.TryGetReadyAddon("Talk", out addr)
            && AddonInterop.IsAddonFullyLoadedAndReady(addr)
            && interaction.WorldInteractionAttempts > 0)
        {
            return true;
        }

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
        var target = this.targetManager.Target;
        if (target is null || target.Address == IntPtr.Zero) return false;
        if (interaction.NpcDialogue.Active && target.Address == interaction.NpcFateActionTargetAddress) return true;
        // Identity comes from the game's FATE starter/objective ids, so prompts are trusted in any client language;
        // trusted prompts fall back to the first viable option / Yes instead of English keyword matching.
        var live = this.mainWindow.GetLiveFateByKey(interaction.FateKey);
        return live is not null && Vector3.Distance(playerPosition, target.Position) <= FateInteractionReachDistance + 2f
            && this.mainWindow.IsFateInteractionNpc(target, live);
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
        List<int> viableIndices = [];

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
            var proceedIndex = viableIndices.FirstOrDefault(index => choices[index].Contains("proceed", StringComparison.OrdinalIgnoreCase), -1);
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

        return AddonInterop.IsAddonVisibleAndReady(addonAddress);
    }

    private static string? ReadAddonString(IntPtr addonAddress, int index)
        => AddonInterop.ReadAddonString(addonAddress, index);

    private static List<string> ReadSelectStringChoices(IntPtr addonAddress)
        => AddonInterop.ReadSelectStringChoices(addonAddress);

    private static List<string> ReadSelectIconStringChoices(IntPtr addonAddress)
        => AddonInterop.ReadSelectIconStringChoices(addonAddress);

    private static void ClickTalkAddon(IntPtr addonAddress)
        => AddonInterop.ClickTalkAddon(addonAddress);
}




