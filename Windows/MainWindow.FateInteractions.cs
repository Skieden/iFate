using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Dalamud.Memory;
using Dalamud.Utility;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private static readonly Regex FateInteractionWhitespace = new("\\s+", RegexOptions.Compiled);
    private static readonly Regex FateInteractionKeywordRegex = new("[A-Za-z0-9']+", RegexOptions.Compiled);
    private static readonly string[] FatePromptPositiveTokens =
    [
        "fate", "join", "participate", "accept", "begin", "start", "ready", "commence", "aid", "assist", "help", "protect", "defend", "challenge", "undertake", "proceed", "sync",
        "soup", "barometz"
    ];
    private static readonly string[] FatePromptNegativeTokens =
    [
        "abandon", "cancel", "decline", "delete", "discard", "exchange", "leave", "purchase", "quit", "repair", "replace", "return to", "sell", "stop", "teleport", "ticket", "withdraw"
    ];
    private static readonly string[] FateChoicePositiveTokens =
    [
        "accept", "aid", "assist", "begin", "challenge", "commence", "continue", "defend", "help", "join", "participate", "prepare", "proceed", "ready", "start", "undertake", "yes"
    ];
    private static readonly string[] FateChoiceNegativeTokens =
    [
        "abandon", "back", "cancel", "decline", "exit", "later", "leave", "never mind", "no", "not now", "nothing", "quit", "stop", "withdraw"
    ];
    private const float FateInteractionReachDistance = 6f;
    private const float FateInteractionDestinationTolerance = 18f;
    private const double FateInteractionActionCooldownSeconds = 0.75d;
    private const double FateInteractionCompletionSeconds = 1.5d;
    private const double FateInteractionIdleTimeoutSeconds = 6d;
    private const double FateInteractionSessionTimeoutSeconds = 450d;
    private const double FateInteractionMissingLiveFateGraceSeconds = 2d;
    private const double FateInteractionStaleDialogClearSeconds = 8d;
    private const double FateLevelSyncRetrySeconds = 2d;
    private const int FateLevelSyncMaxAttempts = 3;
    private const double FateInteractionLiveDebugIntervalSeconds = 2.5d;
    private const double FateInteractionMissingDebugIntervalSeconds = 8d;

    private FateInteractionState? activeFateInteraction;

    private void ProcessFateInteractionAutomation()
    {
        using var scope = this.ProfileRuntimeFunction(10d, reportWarning: false);

        var interaction = this.activeFateInteraction;
        if (interaction is null)
        {
            return;
        }

        if (!this.ShouldRetainFateInteractionState())
        {
            this.ClearActiveFateInteraction(interaction);
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null || !this.clientState.IsLoggedIn || this.clientState.TerritoryType != interaction.TerritoryTypeRowId)
        {
            this.ClearActiveFateInteraction(interaction);
            return;
        }

        var now = DateTime.UtcNow;
        var liveFate = this.GetLiveFateByKey(interaction.FateKey);
        if (!this.EnsureActiveFateInteractionContext(interaction, localPlayer.Position, liveFate))
        {
            return;
        }

        this.ObserveActiveFateCombatLearning(interaction, liveFate, localPlayer.Position);
        this.RefreshCombatLearningDecision(interaction);

        if (interaction.BossModCombatActive || interaction.WrathComboCombatActive || interaction.RotationSolverCombatActive || interaction.NativeCombatActive)
        {
            this.ProcessActiveCombatSession(interaction, liveFate);
            return;
        }

        if (liveFate is null)
        {
            var missingSinceUtc = interaction.LastLiveFateUtc == DateTime.MinValue ? interaction.ArmedUtc : interaction.LastLiveFateUtc;
            var missingLiveFateSeconds = (now - missingSinceUtc).TotalSeconds;
            if (!this.condition[ConditionFlag.InCombat] && !this.IsAnyFateDialogOpen() && missingLiveFateSeconds >= FateInteractionMissingLiveFateGraceSeconds)
            {
                this.pluginLog?.Information("Cleared FATE interaction state for {FateName}; the FATE is no longer active.", interaction.FateName);
                this.ClearActiveFateInteraction(interaction);
                return;
            }

            if (missingLiveFateSeconds >= FateInteractionStaleDialogClearSeconds)
            {
                this.pluginLog?.Information("Cleared FATE interaction state for {FateName}; live FATE state did not return after {Seconds:0.0}s.", interaction.FateName, missingLiveFateSeconds);
                this.ClearActiveFateInteraction(interaction);
                return;
            }
        }

        var preferNpcInteraction = this.ShouldPreferNpcInteraction(
            interaction.FateKey,
            interaction.FateName,
            interaction.TerritoryTypeRowId,
            interaction.Destination);

        if (string.IsNullOrEmpty(interaction.ActiveModuleId))
        {
            var resolution = this.ResolveFateModule(interaction.FateKey, interaction.FateName, interaction.TerritoryTypeRowId, interaction.Destination);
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
            this.ClearActiveFateInteraction(interaction);
            return;
        }

        if (interaction.UiActionCount > 0
            && !this.IsAnyFateDialogOpen()
            && (now - interaction.LastActionUtc).TotalSeconds >= FateInteractionCompletionSeconds)
        {
            if (this.TryActivateConfiguredCombatEngine(interaction, liveFate, preferNpcInteraction))
            {
                return;
            }

            if (this.ShouldKeepFateInteractionArmed(interaction, liveFate, preferNpcInteraction))
            {
                this.SetRouteActionStatus($"Handled FATE interaction for {interaction.FateName}; waiting for level sync or combat handoff.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            }
            else
            {
                var fateName = interaction.FateName;
                this.ClearActiveFateInteraction(interaction);
                this.SetRouteActionStatus($"Handled FATE interaction for {fateName}.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
                return;
            }
        }

        if (interaction.WorldInteractionAttempts > 0
            && interaction.UiActionCount == 0
            && !this.IsAnyFateDialogOpen()
            && (now - interaction.LastActionUtc).TotalSeconds >= FateInteractionIdleTimeoutSeconds)
        {
            if (liveFate is not null && this.TryActivateConfiguredCombatEngine(interaction, liveFate, preferNpcInteraction))
            {
                return;
            }

            if (!this.ShouldKeepFateInteractionArmed(interaction, liveFate, preferNpcInteraction))
            {
                var fateName = interaction.FateName;
                this.ClearActiveFateInteraction(interaction);
                this.SetRouteActionStatus($"Arrived near {fateName}; no FATE prompt appeared.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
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
            if (liveFate is not null && this.TryActivateConfiguredCombatEngine(interaction, liveFate, preferNpcInteraction))
            {
                return;
            }

            if (!this.ShouldKeepFateInteractionArmed(interaction, liveFate, preferNpcInteraction))
            {
                var fateName = interaction.FateName;
                this.ClearActiveFateInteraction(interaction);
                this.SetRouteActionStatus($"Arrived near {fateName}; no FATE prompt appeared.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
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
            && this.TryProcessNpcFateActionEngine(interaction, liveFate, localPlayer.Position, preferNpcInteraction))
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
            if (liveFate is not null && this.TryActivateConfiguredCombatEngine(interaction, liveFate, preferNpcInteraction))
            {
                return;
            }

            if (this.ShouldKeepFateInteractionArmed(interaction, liveFate, preferNpcInteraction))
            {
                this.SetRouteActionStatus($"Arrived near {interaction.FateName}; waiting for combat handoff.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
                return;
            }

            var fateName = interaction.FateName;
            this.ClearActiveFateInteraction(interaction);
            this.SetRouteActionStatus($"Handled arrival automation for {fateName}.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
            return;
        }

        if (this.configuration.AutoInteractFateTargets && liveFate is not null)
        {
            _ = this.TryInteractWithNearbyFateTarget(localPlayer.Position, liveFate, preferNpcInteraction);
        }

        if (liveFate is not null)
        {
            _ = this.TryActivateConfiguredCombatEngine(interaction, liveFate, preferNpcInteraction);
        }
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

    private bool BeginFateInteractionAutomation(ActiveArrivalState arrival)
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        if (this.IsAutomationSafetyLockoutActive())
        {
            this.activeFateInteraction = null;
            return false;
        }

        if (!this.ShouldRetainFateInteractionState())
        {
            this.activeFateInteraction = null;
            return false;
        }

        var liveFate = this.GetLiveFateByKey(arrival.FateKey);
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
            Behavior = this.ResolveFateModule(arrival.FateKey, arrival.FateName, arrival.TerritoryTypeRowId, arrival.Destination).Hints.Behavior,
        };

        this.RefreshCombatLearningDecision(this.activeFateInteraction);

        return true;
    }

    private bool TryLevelSyncForActiveFate(Vector3 playerPosition, int playerLevel, IFate? liveFate = null)
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        var interaction = this.activeFateInteraction;
        if (interaction is null)
        {
            return false;
        }

        liveFate ??= this.GetLiveFateByKey(interaction.FateKey);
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
        var activationDistance = Math.Max(FateArrivalDistance, liveFate.Radius + 2f);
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

        if (this.TryExecuteGameCommand("/levelsync on"))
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

        this.SetRouteActionStatus($"Waiting for level sync for {interaction.FateName}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        return true; // We performed an action (or tried to), yield until next frame to check status
    }

    private unsafe bool TryHandleFateYesNoPrompt(Vector3 playerPosition)
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        var interaction = this.activeFateInteraction;
        if (interaction is null
            || !CanIssueFateInteractionUiAction(interaction)
            || !this.TryGetReadyAddon("SelectYesno", out AddonSelectYesno* addon))
        {
            return false;
        }

        var prompt = ReadYesNoPrompt(addon);
        if (string.IsNullOrWhiteSpace(prompt))
        {
            return false;
        }

        var contextConfirmed = this.IsFateInteractionContextConfirmed(interaction, playerPosition);
        if (!ShouldAcceptFatePrompt(interaction, prompt, contextConfirmed))
        {
            return false;
        }

        ((AtkUnitBase*)addon)->FireCallbackInt(0);
        this.RecordFateInteractionUiAction($"Accepted FATE confirmation for {interaction.FateName}.");
        return true;
    }

    private unsafe bool TryHandleFateSelectStringPrompt(Vector3 playerPosition)
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        var interaction = this.activeFateInteraction;
        if (interaction is null
            || !CanIssueFateInteractionUiAction(interaction)
            || !this.TryGetReadyAddon("SelectString", out AddonSelectString* addon))
        {
            return false;
        }

        var unitBase = (AtkUnitBase*)addon;
        var prompt = ReadAddonString(unitBase, 2);
        var choices = ReadSelectStringChoices(unitBase);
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

        unitBase->FireCallbackInt(choiceIndex.Value);
        this.RecordFateInteractionUiAction($"Selected FATE option for {interaction.FateName}.");
        return true;
    }

    private unsafe bool TryHandleFateSelectIconStringPrompt(Vector3 playerPosition)
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        var interaction = this.activeFateInteraction;
        if (interaction is null
            || !CanIssueFateInteractionUiAction(interaction)
            || !this.TryGetReadyAddon("SelectIconString", out AddonSelectIconString* addon))
        {
            return false;
        }

        var unitBase = (AtkUnitBase*)addon;
        var prompt = ReadAddonString(unitBase, 3);
        var choices = ReadSelectIconStringChoices(unitBase);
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

        unitBase->FireCallbackInt(choiceIndex.Value);
        this.RecordFateInteractionUiAction($"Selected icon choice for {interaction.FateName}.");
        return true;
    }

    private unsafe bool TryHandleFateTalkPrompt(Vector3 playerPosition)
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        var interaction = this.activeFateInteraction;
        if (interaction is null
            || !CanIssueFateInteractionUiAction(interaction)
            || !this.TryGetReadyAddon("Talk", out AtkUnitBase* addon))
        {
            return false;
        }

        if (!this.IsFateInteractionContextConfirmed(interaction, playerPosition))
        {
            return false;
        }

        ClickTalkAddon(addon);
        this.RecordFateInteractionUiAction($"Advanced FATE dialogue for {interaction.FateName}.");
        return true;
    }

    private bool TryInteractWithNearbyFateTarget(Vector3 playerPosition, IFate liveFate, bool preferNpcInteraction)
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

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

        if (!this.IsPlayerWithinActiveFateBounds(playerPosition, liveFate, interaction.Destination))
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

        return this.TryOpenObjectInteraction(candidate, interaction);
    }

    private IGameObject? GetPreferredFateInteractionTarget(Vector3 playerPosition, Vector3 destination)
    {
        var currentTarget = this.targetManager.Target;
        if (this.IsValidFateInteractionTarget(currentTarget, playerPosition, destination))
        {
            return currentTarget;
        }

        var candidates = this.objectTable
            .Where(candidate => this.IsValidFateInteractionTarget(candidate, playerPosition, destination))
            .OrderBy(candidate => Vector3.Distance(playerPosition, candidate!.Position) + (0.35f * Vector3.Distance(destination, candidate.Position)))
            .Take(2)
            .ToList();

        if (candidates.Count != 1)
        {
            return null;
        }

        return candidates[0];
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

    private unsafe bool TryOpenObjectInteraction(IGameObject candidate, FateInteractionState interaction)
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

        this.ResetNpcFateActionState(interaction, stopMovement: true, clearTarget: false);

        targetSystem->OpenObjectInteraction((GameObject*)candidate.Address);
        interaction.WorldInteractionAttempts++;
        interaction.LastActionUtc = DateTime.UtcNow;
        this.pluginLog?.Information("Opened interaction with {TargetName} for {FateName}", candidate.Name, interaction.FateName);
        this.SetRouteActionStatus($"Interacting with {candidate.Name} for {interaction.FateName}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        return true;
    }

    private void ClearTrackedFateInteractionTarget(IntPtr trackedAddress)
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

    private unsafe bool IsAnyFateDialogOpen()
    {
        return false;
    }

    private unsafe static string? ReadYesNoPrompt(AddonSelectYesno* addon)
    {
        if (addon == null)
        {
            return null;
        }

        if (addon->PromptText != null)
        {
            return NormalizeAddonText(addon->PromptText->NodeText.ExtractText());
        }

        return ReadAddonString((AtkUnitBase*)addon, 0);
    }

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
        this.SetRouteActionStatus(status, new Vector4(0.44f, 0.86f, 0.58f, 1f));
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

    private unsafe bool TryGetReadyAddon<T>(string addonName, out T* addon) where T : unmanaged
    {
        var addonPtr = this.gameGui.GetAddonByName(addonName, 1);
        addon = (T*)addonPtr.Address;
        if (addon == null)
        {
            return false;
        }

        var unitBase = (AtkUnitBase*)addon;
        return unitBase->IsFullyLoaded() && unitBase->IsReady;
    }

    private unsafe static string? ReadAddonString(AtkUnitBase* addon, int index)
    {
        if (addon == null || addon->AtkValues == null || index < 0 || index >= addon->AtkValuesCount)
        {
            return null;
        }

        return NormalizeAddonText(addon->AtkValues[index].GetValueAsString());
    }

    private unsafe static List<string> ReadSelectStringChoices(AtkUnitBase* addon)
    {
        var choices = new List<string>();
        if (addon == null || addon->AtkValues == null)
        {
            return choices;
        }

        for (var index = 7; index < addon->AtkValuesCount; index++)
        {
            if (!IsStringValue(addon->AtkValues[index].Type))
            {
                continue;
            }

            var text = NormalizeAddonText(addon->AtkValues[index].GetValueAsString());
            if (!string.IsNullOrWhiteSpace(text))
            {
                choices.Add(text);
            }
        }

        return choices;
    }

    private unsafe static List<string> ReadSelectIconStringChoices(AtkUnitBase* addon)
    {
        var choices = new List<string>();
        if (addon == null || addon->AtkValues == null || addon->AtkValuesCount <= 5)
        {
            return choices;
        }

        var count = addon->AtkValues[5].Int;
        if (count <= 0)
        {
            return choices;
        }

        for (var index = 0; index < count; index++)
        {
            var atkValueIndex = (index * 3) + 7;
            if (atkValueIndex >= addon->AtkValuesCount)
            {
                break;
            }

            choices.Add(NormalizeAddonText(addon->AtkValues[atkValueIndex].GetValueAsString()) ?? string.Empty);
        }

        return choices;
    }

    private static bool IsStringValue(FFXIVClientStructs.FFXIV.Component.GUI.ValueType type)
    {
        var baseType = type & FFXIVClientStructs.FFXIV.Component.GUI.ValueType.TypeMask;
        return baseType is FFXIVClientStructs.FFXIV.Component.GUI.ValueType.String
            or FFXIVClientStructs.FFXIV.Component.GUI.ValueType.String8
            or FFXIVClientStructs.FFXIV.Component.GUI.ValueType.WideString;
    }

    private static string? NormalizeAddonText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return FateInteractionWhitespace.Replace(value, " ").Trim();
    }

    private unsafe static void ClickTalkAddon(AtkUnitBase* addon)
    {
        AtkEvent* atkEvent = stackalloc AtkEvent[1];
        *atkEvent = new AtkEvent
        {
            Listener = (AtkEventListener*)addon,
            Target = &AtkStage.Instance()->AtkEventTarget,
            Param = 0,
            NextEvent = null,
        };

        AtkEventData* eventData = stackalloc AtkEventData[1];
        Unsafe.InitBlockUnaligned(eventData, 0, (uint)Unsafe.SizeOf<AtkEventData>());

        addon->ReceiveEvent((AtkEventType)3, 0, atkEvent, eventData);
        addon->ReceiveEvent((AtkEventType)9, 0, atkEvent, eventData);
        addon->ReceiveEvent((AtkEventType)4, 0, atkEvent, eventData);
    }

    private sealed class FateInteractionState
    {
        public required string FateKey { get; init; }

        public required string FateName { get; init; }

        public required uint TerritoryTypeRowId { get; init; }

        public required Vector3 Destination { get; init; }

        public required string[] Keywords { get; init; }

        public required DateTime ArmedUtc { get; init; }

        public FateBehaviorType Behavior { get; set; }

        public string ActiveModuleId { get; set; } = string.Empty;

        public DateTime LastActionUtc { get; set; }

        public DateTime LastDebugLogUtc { get; set; }

        public DateTime LastLiveFateUtc { get; set; }

        public bool? LastDebugLive { get; set; }

        public bool? LastDebugPreferNpc { get; set; }

        public bool? LastDebugSynced { get; set; }

        public bool? LastDebugInCombat { get; set; }

        public DateTime LastLevelSyncAttemptUtc { get; set; }

        public int LevelSyncAttempts { get; set; }

        public bool LevelSyncCompleted { get; set; }

        public int WorldInteractionAttempts { get; set; }

        public int UiActionCount { get; set; }

        public DateTime LastNpcFateActionTargetUtc { get; set; }

        public DateTime LastNpcFateActionMoveAttemptUtc { get; set; }

        public DateTime LastNpcFateActionStatusUtc { get; set; }

        public bool NpcFateActionMoveActive { get; set; }

        public IntPtr NpcFateActionTargetAddress { get; set; }

        public string NpcFateActionTargetName { get; set; } = string.Empty;

        public Vector3 NpcFateActionTargetPosition { get; set; }

        public bool BossModCombatActive { get; set; }

        public bool SuppressBossModForCurrentEncounter { get; set; }

        public DateTime LastBossModHandoffAttemptUtc { get; set; }

        public DateTime LastBossModStatusUtc { get; set; }

        public DateTime LastBossModLiveFateUtc { get; set; }

        public DateTime BossModActivatedUtc { get; set; }

        public bool BossModOriginalPresetKnown { get; set; }

        public string BossModOriginalPresetName { get; set; } = string.Empty;

        public bool BossModOriginalAiPresetKnown { get; set; }

        public string BossModOriginalAiPresetName { get; set; } = string.Empty;

        public string BossModDesiredPresetName { get; set; } = string.Empty;

        public string BossModDesiredAiPresetName { get; set; } = string.Empty;

        public bool WrathComboCombatActive { get; set; }

        public DateTime LastWrathComboHandoffAttemptUtc { get; set; }

        public DateTime LastWrathComboStatusUtc { get; set; }

        public DateTime LastWrathComboLiveFateUtc { get; set; }

        public DateTime WrathComboActivatedUtc { get; set; }

        public Guid? WrathComboLease { get; set; }

        public bool RotationSolverCombatActive { get; set; }

        public DateTime LastRotationSolverHandoffAttemptUtc { get; set; }

        public DateTime LastRotationSolverStatusUtc { get; set; }

        public DateTime LastRotationSolverLiveFateUtc { get; set; }

        public DateTime RotationSolverActivatedUtc { get; set; }

        public DateTime LastCombatMobilityMoveAttemptUtc { get; set; }

        public DateTime LastCombatMobilityStatusUtc { get; set; }

        public DateTime LastCombatMobilityRetargetUtc { get; set; }

        public bool CombatMobilityMoveActive { get; set; }

        public IntPtr CombatMobilityTargetAddress { get; set; }

        public string CombatMobilityTargetName { get; set; } = string.Empty;

        public Vector3 CombatMobilityDestination { get; set; }

        public string CombatMobilityDirective { get; set; } = string.Empty;

        public string CombatRadarSummary { get; set; } = string.Empty;

        public DateTime LastCombatSurvivalActionAttemptUtc { get; set; }

        public bool NativeCombatActive { get; set; }

        public DateTime LastNativeCombatHandoffAttemptUtc { get; set; }

        public DateTime LastNativeCombatStatusUtc { get; set; }

        public DateTime LastNativeCombatLiveFateUtc { get; set; }

        public DateTime NativeCombatActivatedUtc { get; set; }

        public DateTime LastNativeCombatRetargetUtc { get; set; }

        public DateTime LastNativeCombatActionAttemptUtc { get; set; }

        public DateTime LastNativeCombatMoveAttemptUtc { get; set; }

        public bool NativeCombatMoveActive { get; set; }

        public Vector3 NativeCombatMoveDestination { get; set; }

        public IntPtr NativeCombatTargetAddress { get; set; }

        public string NativeCombatTargetName { get; set; } = string.Empty;

        public string NativeCombatLastActionLabel { get; set; } = string.Empty;

        public uint NativeCombatLastActionId { get; set; }

        public int NativeCombatLastNearbyClusterSize { get; set; }

        public float NativeCombatLastTargetScore { get; set; }

        public DateTime LastCombatLearningObservationUtc { get; set; }

        public DateTime LastCombatLearningGateStatusUtc { get; set; }

        public bool CombatLearningAttemptRecorded { get; set; }

        public DateTime LearningCombatStartedUtc { get; set; }

        public double LearningTimeToCombatSeconds { get; set; } = -1d;

        public int LearningPeakNearbyHostiles { get; set; }

        public bool LearningSawAggroOnApproach { get; set; }

        public bool LearningSawPotentialPullWindow { get; set; }

        public bool LearningSawSwarmPressure { get; set; }

        public bool LearningSawDamagedTarget { get; set; }

        public bool LearningEnteredCombatBeforeInteraction { get; set; }

        public string LearningPrimaryMobName { get; set; } = string.Empty;

        public double LearningPrimaryMobMaxHp { get; set; }

        public string LearnedCombatLabel { get; set; } = string.Empty;

        public string LearnedCombatDetail { get; set; } = string.Empty;

        public bool LearnedOnlyAttackInCombat { get; set; }

        public bool LearnedRequireExistingCombat { get; set; }

        public int LearnedCombatSampleCount { get; set; }

        public string LearnedDominantMobName { get; set; } = string.Empty;
    }
}
