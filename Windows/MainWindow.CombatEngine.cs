using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using iFate;
using iFate.Services.Combat;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const double CombatDialogOpenBypassSeconds = 2d;
    private DateTime lastCombatBackendCompatibilityLogUtc = DateTime.MinValue;

    internal bool ShouldRetainFateInteractionState()
        => this.configuration.AutoAcceptFateDialogs
            || this.configuration.AutoInteractFateTargets
            || this.configuration.AutoLevelSyncAtFates
            || this.configuration.CombatEngine != CombatEngineKind.Manual;

    private string BuildCombatEngineSummary()
        => this.configuration.CombatEngine switch
        {
            CombatEngineKind.AdaptiveHybrid => this.BuildAdaptiveCombatEngineSummary(),
            CombatEngineKind.InternalTactical => this.BuildNativeCombatEngineSummary(),
            CombatEngineKind.BossModReborn => this.BuildBossModCombatEngineSummary(),
            CombatEngineKind.WrathCombo => this.BuildWrathComboCombatEngineSummary(),
            CombatEngineKind.RotationSolverReborn => this.BuildRotationSolverCombatEngineSummary(),
            _ => "Combat remains manual.",
        };

    private void DrawCombatEngineSettings()
    {
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Combat engine");

        var selectedEngine = this.configuration.CombatEngine;
        if (ImGui.BeginCombo("Combat backend", this.GetCombatEngineDisplayName(selectedEngine)))
        {
            foreach (var engine in Enum.GetValues<CombatEngineKind>())
            {
                var isSelected = engine == selectedEngine;
                if (ImGui.Selectable(this.GetCombatEngineDisplayName(engine), isSelected))
                {
                    this.SetCombatEngine(engine);
                    selectedEngine = engine;
                }

                if (isSelected)
                {
                    ImGui.SetItemDefaultFocus();
                }
            }

            ImGui.EndCombo();
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "Only one combat engine can be armed at a time. Switching engines releases the current handoff before the next one activates.");

        var adaptiveLearning = this.configuration.EnableAdaptiveCombatLearning;
        if (ImGui.Checkbox("Adaptive combat learning", ref adaptiveLearning))
        {
            this.configuration.EnableAdaptiveCombatLearning = adaptiveLearning;
            this.configuration.Save();
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "Learns whether a FATE usually aggros on approach, waits for a pull, or collapses into dense swarms, then tightens handoff posture around successful runs.");

        if (this.combatLearningStore.Count > 0)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Learned encounters: {this.combatLearningStore.Count}");
        }

        this.DrawCombatBackendCompatibilitySummary();

        switch (this.configuration.CombatEngine)
        {
            case CombatEngineKind.AdaptiveHybrid:
                this.DrawAdaptiveCombatEngineSettings();
                break;
            case CombatEngineKind.InternalTactical:
                this.DrawNativeCombatEngineSettings();
                break;
            case CombatEngineKind.BossModReborn:
                this.DrawBossModEngineSettings();
                break;
            case CombatEngineKind.WrathCombo:
                this.DrawWrathComboEngineSettings();
                break;
            case CombatEngineKind.RotationSolverReborn:
                this.DrawRotationSolverEngineSettings();
                break;
            default:
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Manual combat is selected. iFate will stop after routing, landing, prompts, and level sync.");
                break;
        }
    }

    private void SetCombatEngine(CombatEngineKind nextEngine)
    {
        if (this.configuration.CombatEngine == nextEngine)
        {
            return;
        }

        this.configuration.CombatEngine = nextEngine;
        this.configuration.EnableBossModCombatEngine = nextEngine == CombatEngineKind.BossModReborn;
        this.configuration.Save();

        if (this.activeFateInteraction is { } interaction && this.combatCoordinator.HasAnyActiveBackend(this.BuildCombatSessionSnapshot(interaction)))
        {
            this.StopAnyCombatSession(interaction, $"Combat engine switched to {this.GetCombatEngineDisplayName(nextEngine)}.", clearInteraction: false);
        }
    }

    private string GetCombatEngineDisplayName(CombatEngineKind engine)
        => this.combatCoordinator.GetEngineDisplayName(engine);

    internal bool TryActivateConfiguredCombatEngine(FateInteractionState interaction, IFate? liveFate, bool preferNpcInteraction, bool force = false)
    {
        if (liveFate is null)
        {
            this.pluginLog?.Information("TryActivateConfiguredCombatEngine: no live FATE for {FateName}", interaction.FateName);
            return false;
        }

        this.RefreshCombatLearningDecision(interaction);

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is not null && !this.IsCombatEnginePositionEligible(interaction, liveFate, localPlayer.Position))
        {
            if (this.configuration.CombatEngine == CombatEngineKind.RotationSolverReborn)
            {
                this.LogRotationSolverStatus(interaction, $"Rotation Solver Reborn is waiting for {interaction.FateName}; the player is outside the live FATE bounds.", warning: false);
            }

            this.pluginLog?.Information(
                "TryActivateConfiguredCombatEngine: position ineligible - fate={FateName}, engine={Engine}, playerPos={PlayerPos}",
                interaction.FateName,
                this.configuration.CombatEngine,
                localPlayer.Position);
            return false;
        }

        // User-requested mode: keep combat backend on Wrath Combo and avoid
        // drifting back to other engines during live automation.
        var engine = CombatEngineKind.WrathCombo;
        if (this.configuration.CombatEngine != CombatEngineKind.WrathCombo)
        {
            var previousEngine = this.configuration.CombatEngine;
            this.configuration.CombatEngine = CombatEngineKind.WrathCombo;
            this.configuration.EnableBossModCombatEngine = false;
            this.configuration.Save();
            this.pluginLog?.Information(
                "TryActivateConfiguredCombatEngine: forcing combat backend to {Engine} (was {PreviousEngine})",
                CombatEngineKind.WrathCombo,
                previousEngine);
        }

        // Record chosen engine and attempt activation; log result for diagnostics.
        this.pluginLog?.Information("TryActivateConfiguredCombatEngine: attempting engine {Engine} for {FateName}", engine, interaction.FateName);
        var activationPlan = this.combatCoordinator.BuildConfiguredActivationExecutionPlan(
            engine,
            interaction.SuppressBossModForCurrentEncounter,
            force,
            this.ShouldHoldLeaseFreeCombatActivation(interaction, CombatEngineKind.BossModReborn),
            this.ShouldHoldLeaseFreeCombatActivation(interaction, CombatEngineKind.RotationSolverReborn));

        var result = this.combatActivationExecution.ExecuteConfiguredActivationPlan(
            activationPlan,
            activateAdaptive: () => this.TryActivateAdaptiveCombat(interaction, liveFate, preferNpcInteraction, force),
            activateBackendSequence: sequence => this.TryActivateBackendSequence(interaction, liveFate, preferNpcInteraction, sequence),
            handleLearningHold: engineName => this.LogCombatLearningHold(
                interaction,
                engineName ?? this.GetCombatEngineDisplayName(engine)) && false);

        if (!result)
        {
            this.pluginLog?.Information("TryActivateConfiguredCombatEngine: engine {Engine} failed to activate for {FateName}", engine, interaction.FateName);
            if ((DateTime.UtcNow - this.lastCombatBackendCompatibilityLogUtc).TotalSeconds >= 2d)
            {
                this.lastCombatBackendCompatibilityLogUtc = DateTime.UtcNow;
                this.LogCombatBackendCompatibilitySnapshot(engine, interaction.FateName);
            }
        }

        return result;
    }

    private CombatBackendActivationAdapter BuildCombatBackendActivationAdapter(
        FateInteractionState interaction,
        IFate? liveFate,
        bool preferNpcInteraction)
        => new(
            ActivateBossMod: _ => this.TryActivateBossModCombat(interaction, liveFate, preferNpcInteraction),
            ActivateWrathCombo: plan => this.TryActivateWrathComboCombat(interaction, liveFate, preferNpcInteraction, plan.AllowOverride),
            ActivateRotationSolverReborn: plan => this.TryActivateRotationSolverCombat(interaction, liveFate, preferNpcInteraction, plan.AllowOverride),
            ActivateInternalTactical: plan => this.TryActivateNativeCombat(interaction, liveFate, preferNpcInteraction, plan.AllowOverride));

    private bool TryActivatePlannedBackend(
        FateInteractionState interaction,
        IFate? liveFate,
        bool preferNpcInteraction,
        CombatBackendInvocationPlan plan)
        => this.combatActivationExecution.ExecuteBackendInvocation(
            plan,
            this.BuildCombatBackendActivationAdapter(interaction, liveFate, preferNpcInteraction));

    private bool TryActivateBackendSequence(
        FateInteractionState interaction,
        IFate? liveFate,
        bool preferNpcInteraction,
        IReadOnlyList<CombatBackendInvocationPlan> sequence)
    {
        var adapter = this.BuildCombatBackendActivationAdapter(interaction, liveFate, preferNpcInteraction);
        return this.combatActivationExecution.ExecuteBackendSequence(
            sequence,
            tryActivateBackend: plan => this.combatActivationExecution.ExecuteBackendInvocation(plan, adapter),
            onFallbackActivated: plan => this.pluginLog?.Information(
                "BossMod fallback selected {Engine} for {FateName} after no active module was reported.",
                this.GetCombatEngineDisplayName(plan.Engine),
                interaction.FateName));
    }

    internal bool TryStartBackendActivation(
        Func<bool> isBackendAvailable,
        Action<string, bool> logStatus,
        string unavailableMessage,
        Func<bool> activateBackend,
        string activationFailureMessage)
    {
        if (!isBackendAvailable())
        {
            logStatus(unavailableMessage, true);
            return false;
        }

        if (!activateBackend())
        {
            logStatus(activationFailureMessage, true);
            return false;
        }

        return true;
    }

    private bool IsCombatEnginePositionEligible(FateInteractionState interaction, IFate liveFate, Vector3 playerPosition)
    {
        if (this.IsPlayerWithinActiveFateBounds(playerPosition, liveFate, interaction.Destination))
        {
            return true;
        }

        if (!this.condition[ConditionFlag.InCombat])
        {
            return false;
        }

        return this.GetNearbyFateBattleTargets(liveFate, playerPosition).Count > 0;
    }

    internal void ProcessActiveCombatSession(FateInteractionState interaction, IFate? liveFate)
    {
        this.combatCoordinator.RouteActiveBackend(
            this.BuildCombatSessionSnapshot(interaction),
            onRotationSolver: () => this.ProcessRotationSolverCombatSession(interaction, liveFate),
            onWrathCombo: () => this.ProcessWrathComboCombatSession(interaction, liveFate),
            onBossMod: () => this.ProcessBossModCombatSession(interaction, liveFate),
            onInternal: () => this.ProcessNativeCombatSession(interaction, liveFate));
    }

    internal void StopAnyCombatSession(FateInteractionState interaction, string? statusMessage, bool clearInteraction)
    {
        this.combatCoordinator.RouteActiveBackend(
            this.BuildCombatSessionSnapshot(interaction),
            onRotationSolver: () => this.StopRotationSolverCombatSession(interaction, statusMessage, clearInteraction),
            onWrathCombo: () => this.StopWrathComboCombatSession(interaction, statusMessage, clearInteraction),
            onBossMod: () => this.StopBossModCombatSession(interaction, statusMessage, clearInteraction),
            onInternal: () => this.StopNativeCombatSession(interaction, statusMessage, clearInteraction),
            onNone: () =>
            {
                if (clearInteraction && ReferenceEquals(this.activeFateInteraction, interaction))
                {
                    this.FinalizeCombatLearningAttempt(interaction, completed: false, DateTime.UtcNow);
                    this.ReleaseActiveFateInteractionReference(interaction);
                }
            });
    }

    private CombatActivationGateResult EvaluateCombatActivationGate(
        FateInteractionState interaction,
        bool hasLiveFate,
        bool selectedForEncounter,
        bool backendAlreadyActive,
        bool anotherBackendActive,
        DateTime lastAttemptUtc,
        double retrySeconds,
        bool preferNpcInteraction)
    {
        var dialogOpen = this.IsAnyFateDialogOpen();
        if (dialogOpen)
        {
            if (interaction.DialogOpenSinceUtc == DateTime.MinValue)
            {
                interaction.DialogOpenSinceUtc = DateTime.UtcNow;
            }
        }
        else
        {
            interaction.DialogOpenSinceUtc = DateTime.MinValue;
        }

        var dialogOpenBypass = this.ShouldBypassDialogOpenGate(interaction, dialogOpen);
        return this.combatActivationGate.Evaluate(
            new CombatActivationGateContext(
                HasLiveFate: hasLiveFate,
                SelectedForEncounter: selectedForEncounter,
                BackendAlreadyActive: backendAlreadyActive,
                AnotherBackendActive: anotherBackendActive,
                DialogOpen: dialogOpen,
                DialogOpenBypass: dialogOpenBypass,
                LastAttemptUtc: lastAttemptUtc,
                RetrySeconds: retrySeconds,
                AutoLevelSyncAtFates: this.configuration.AutoLevelSyncAtFates,
                LevelSyncCompleted: interaction.LevelSyncCompleted,
                LevelSyncAttempts: interaction.LevelSyncAttempts,
                LevelSyncMaxAttempts: FateConstants.LevelSyncMaxAttempts,
                PreferNpcInteraction: preferNpcInteraction,
                AutoInteractFateTargets: this.configuration.AutoInteractFateTargets,
                WorldInteractionAttempts: interaction.WorldInteractionAttempts,
                UiActionCount: interaction.UiActionCount),
            this.combatBackendPolicy);
    }

    internal bool TryBeginBackendActivation(
        FateInteractionState interaction,
        string engineName,
        bool hasLiveFate,
        bool selectedForEncounter,
        bool backendAlreadyActive,
        bool anotherBackendActive,
        DateTime lastAttemptUtc,
        double retrySeconds,
        bool preferNpcInteraction,
        Action<DateTime> recordAttemptUtc,
        Action<FateInteractionState, string, bool> logStatus,
        string backendNotSelectedMessage,
        string? waitingForLevelSyncMessage = null,
        string? waitingForNpcInteractionMessage = null)
    {
        var gate = this.EvaluateCombatActivationGate(
            interaction,
            hasLiveFate,
            selectedForEncounter,
            backendAlreadyActive,
            anotherBackendActive,
            lastAttemptUtc,
            retrySeconds,
            preferNpcInteraction);
        if (this.HandleCombatActivationBlock(
            interaction,
            engineName,
            gate,
            logStatus,
            backendNotSelectedMessage,
            waitingForLevelSyncMessage,
            waitingForNpcInteractionMessage))
        {
            return false;
        }

        recordAttemptUtc(DateTime.UtcNow);
        return true;
    }

    private bool HandleCombatActivationBlock(
        FateInteractionState interaction,
        string engineName,
        CombatActivationGateResult gate,
        Action<FateInteractionState, string, bool> logStatus,
        string backendNotSelectedMessage,
        string? waitingForLevelSyncMessage = null,
        string? waitingForNpcInteractionMessage = null)
    {
        if (gate.BlockReason == CombatActivationBlockReason.None)
        {
            return false;
        }

        var shouldLog = this.combatActivationBlockFormatting.TryBuildMessage(
            gate.BlockReason,
            engineName,
            interaction.FateName,
            backendNotSelectedMessage,
            out var message,
            waitingForLevelSyncMessage,
            waitingForNpcInteractionMessage);
        if (shouldLog)
        {
            logStatus(interaction, message, false);
        }

        return true;
    }

    private bool ShouldBypassDialogOpenGate(FateInteractionState interaction, bool dialogOpen)
    {
        if (!dialogOpen)
        {
            return false;
        }

        if (interaction.DialogOpenSinceUtc == DateTime.MinValue)
        {
            return false;
        }

        var openSeconds = (DateTime.UtcNow - interaction.DialogOpenSinceUtc).TotalSeconds;
        var staleDialog = openSeconds >= CombatDialogOpenBypassSeconds;
        if (!staleDialog)
        {
            return false;
        }

        return interaction.LevelSyncCompleted
            || interaction.WorldInteractionAttempts > 0
            || interaction.UiActionCount > 0;
    }

    private void LogCombatBackendCompatibilitySnapshot(CombatEngineKind engine, string fateName)
    {
        var nativeProfile = this.GetCurrentNativeCombatProfile();
        var statuses = this.combatBackendCompatibility.GetBackendStatuses(nativeProfile is not null, nativeProfile?.Label);
        if (statuses.Count == 0)
        {
            return;
        }

        var summary = string.Join(
            " | ",
            statuses.Select(status =>
            {
                var capabilities = CombatBackendCompatibilityService.FormatCapabilities(status.Capabilities);
                var capabilitySuffix = string.IsNullOrWhiteSpace(capabilities) ? string.Empty : $", caps={capabilities}";
                return $"{status.DisplayName}: available={status.Available}, summary={status.Summary}{capabilitySuffix}";
            }));
        this.pluginLog?.Warning(
            "Combat backend compatibility snapshot after {Engine} activation failure for {FateName}: {Summary}",
            this.GetCombatEngineDisplayName(engine),
            fateName,
            summary);
    }

    private void DrawCombatBackendCompatibilitySummary()
    {
        if (!ImGui.CollapsingHeader("Backend compatibility"))
        {
            return;
        }

        var nativeProfile = this.GetCurrentNativeCombatProfile();
        var statuses = this.combatBackendCompatibility.GetBackendStatuses(nativeProfile is not null, nativeProfile?.Label);
        foreach (var status in statuses)
        {
            var statusColor = status.Available
                ? new Vector4(0.44f, 0.86f, 0.58f, 1f)
                : status.Installation is not null
                    ? new Vector4(0.95f, 0.78f, 0.34f, 1f)
                    : new Vector4(0.92f, 0.42f, 0.42f, 1f);
            var stateLabel = status.Available
                ? "ready"
                : status.Installation is not null
                    ? "installed"
                    : "missing";
            ImGui.TextColored(statusColor, $"{status.DisplayName}: {stateLabel} | {status.Summary}");

            if (status.Installation is { } installation)
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Plugin: {installation.DisplayName} {installation.EffectiveVersion}");
            }

            var capabilities = CombatBackendCompatibilityService.FormatCapabilities(status.Capabilities);
            if (!string.IsNullOrWhiteSpace(capabilities))
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Capabilities: {capabilities}");
            }

            foreach (var note in status.Notes)
            {
                ImGui.BulletText(note);
            }
        }
    }

    private CombatSessionSnapshot BuildCombatSessionSnapshot(FateInteractionState interaction)
        => this.combatCoordinator.BuildSessionSnapshot(
            interaction.BossModCombatActive,
            interaction.WrathComboCombatActive,
            interaction.RotationSolverCombatActive,
            interaction.NativeCombatActive);
}
