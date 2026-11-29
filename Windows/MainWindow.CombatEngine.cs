using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using iFate;
using iFate.Services;
using iFate.Services.Combat;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const double CombatDialogOpenBypassSeconds = 2d;
    private DateTime lastCombatBackendCompatibilityLogUtc = DateTime.MinValue;
    private DateTime lastBackendStatusRefreshUtc = DateTime.MinValue;
    private string? cachedBackendNativeProfile;
    private IReadOnlyList<CombatBackendStatus> cachedBackendStatuses = [];

    private IReadOnlyList<CombatBackendStatus> GetCachedCombatBackendStatuses()
    {
        var profile = this.GetCurrentNativeCombatProfile();
        var label = profile?.Label;
        var now = DateTime.UtcNow;
        if (this.cachedBackendStatuses.Count == 0 || label != this.cachedBackendNativeProfile
            || now - this.lastBackendStatusRefreshUtc >= TimeSpan.FromSeconds(3))
        {
            this.cachedBackendNativeProfile = label;
            this.cachedBackendStatuses = this.combatBackendCompatibility.GetBackendStatuses(profile is not null, label);
            this.lastBackendStatusRefreshUtc = now;
        }
        return this.cachedBackendStatuses;
    }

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
        if (this.activeFateInteraction is { } changed) { changed.RecoveryEngineOverride = null; changed.CombatRecovery.Reset(); }
        this.lastBackendStatusRefreshUtc = DateTime.MinValue;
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
        // A force request or legacy dialog-bypass rule cannot overtake owned NPC dialogue.
        if (interaction.NpcDialogue.Active || this.IsAnyFateDialogOpen()) return false;
        var engine = this.EffectiveCombatEngine(interaction);
        var now = DateTime.UtcNow;
        if (this.configuration.FarmingRun.AutoRecoverCombat && !interaction.CombatRecovery.CanAttempt(now)) return false;

        if (liveFate is null)
        {
            this.pluginLog?.Information("TryActivateConfiguredCombatEngine: no live FATE for {FateName}", interaction.FateName);
            return false;
        }

        var syncPlayer = this.objectTable.LocalPlayer;
        if (syncPlayer is null || !this.IsFateSyncConfirmed(liveFate))
        {
            interaction.LevelSyncCompleted = false;
            this.SetRouteActionStatus($"Waiting for confirmed level sync at {interaction.FateName}.", new Vector4(.95f, .82f, .42f, 1));
            return false;
        }
        interaction.LevelSyncCompleted = true;

        if (!force && this.IsConfiguredCombatEngineAttemptCoolingDown(interaction, engine, now))
        {
            return false;
        }

        interaction.LastConfiguredCombatEngineAttemptUtc = now;
        interaction.LastCombatActivationBlockReason = CombatActivationBlockReason.None;

        if (this.IsMountedOrMounting() || this.IsInFlight() || this.IsDiving())
        {
            this.EnsureStopMovement("MainWindow.CombatEngine.TryActivateConfiguredCombatEngine (mounted guard)");
            _ = this.TryDismount();
            this.SetRouteActionStatus(
                $"Waiting to dismount before handing {interaction.FateName} to combat.",
                new Vector4(0.84f, 0.76f, 0.50f, 1f));
            this.pluginLog?.Information(
                "TryActivateConfiguredCombatEngine: blocked while mounted/in flight for {FateName}; mounted={Mounted}, inFlight={InFlight}, diving={Diving}",
                interaction.FateName,
                this.IsMountedOrMounting(),
                this.IsInFlight(),
                this.IsDiving());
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

        // Record chosen engine and attempt activation; log result for diagnostics.
        this.pluginLog?.Information(
            "TryActivateConfiguredCombatEngine: attempting engine {Engine} for {FateName} ({FateKey})",
            engine,
            interaction.FateName,
            interaction.FateKey);
        var activationPlan = this.combatCoordinator.BuildConfiguredActivationExecutionPlan(
            engine,
            interaction.SuppressBossModForCurrentEncounter,
            force,
            this.ShouldHoldLeaseFreeCombatActivation(interaction, CombatEngineKind.BossModReborn),
            this.ShouldHoldLeaseFreeCombatActivation(interaction, CombatEngineKind.RotationSolverReborn));

        bool result;
        try { result = this.combatActivationExecution.ExecuteConfiguredActivationPlan(
            activationPlan,
            activateAdaptive: () => this.TryActivateAdaptiveCombat(interaction, liveFate, preferNpcInteraction, force),
            activateBackendSequence: sequence => this.TryActivateBackendSequence(interaction, liveFate, preferNpcInteraction, sequence),
            handleLearningHold: engineName => this.LogCombatLearningHold(
                interaction, engineName ?? this.GetCombatEngineDisplayName(engine)) && false); }
        catch (Exception ex)
        {
            if (!this.RecoverCombatActivation(interaction, engine, "Activation exception: " + ex.GetBaseException().Message)) throw;
            this.pluginLog?.Warning(ex, "Combat activation failed; recovery scheduled."); return false;
        }

        if (!result && interaction.LastCombatActivationBlockReason == CombatActivationBlockReason.None)
        {
            if (this.RecoverCombatActivation(interaction, engine, "Provider unavailable, incompatible with the current job, or rejected activation.")) return false;
            if ((now - interaction.LastConfiguredCombatEngineFailureLogUtc).TotalSeconds >= this.GetConfiguredCombatEngineRetrySeconds(engine))
            {
                interaction.LastConfiguredCombatEngineFailureLogUtc = now;
                this.pluginLog?.Information(
                    "TryActivateConfiguredCombatEngine: engine {Engine} failed to activate for {FateName} ({FateKey})",
                    engine,
                    interaction.FateName,
                    interaction.FateKey);
            }

            if ((DateTime.UtcNow - this.lastCombatBackendCompatibilityLogUtc).TotalSeconds >= 15d)
            {
                this.lastCombatBackendCompatibilityLogUtc = DateTime.UtcNow;
                this.LogCombatBackendCompatibilitySnapshot(engine, interaction.FateName);
            }
        }

        return result;
    }

    private bool IsConfiguredCombatEngineAttemptCoolingDown(FateInteractionState interaction, CombatEngineKind engine, DateTime now)
        => (now - interaction.LastConfiguredCombatEngineAttemptUtc).TotalSeconds < this.GetConfiguredCombatEngineRetrySeconds(engine);

    private double GetConfiguredCombatEngineRetrySeconds(CombatEngineKind engine)
        => engine switch
        {
            CombatEngineKind.InternalTactical => NativeCombatService.NativeCombatRetrySeconds,
            _ => 2d,
        };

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

        return this.GetNearbyFateBattleTargets(interaction, liveFate, playerPosition).Count > 0;
    }

    internal void ProcessActiveCombatSession(FateInteractionState interaction, IFate? liveFate)
    {
        if (this.TryRecoverStalledCombat(interaction, liveFate)) return;
        var wasBossMod = interaction.BossModCombatActive;
        try { this.combatCoordinator.RouteActiveBackend(
            this.BuildCombatSessionSnapshot(interaction),
            onRotationSolver: () => this.ProcessRotationSolverCombatSession(interaction, liveFate),
            onWrathCombo: () => this.ProcessWrathComboCombatSession(interaction, liveFate),
            onBossMod: () => this.ProcessBossModCombatSession(interaction, liveFate),
            onInternal: () => this.ProcessNativeCombatSession(interaction, liveFate)); }
        catch (Exception ex)
        {
            if (!this.RecoverCombatProvider(interaction, wasBossMod ? RecoverableCombatProvider.BossMod : RecoverableCombatProvider.RotationSolver,
                "Combat dispatch exception: " + ex.GetBaseException().Message)) throw;
            this.pluginLog.Warning(ex, "Combat dispatch failed; recovery scheduled.");
        }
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

        interaction.LastCombatActivationBlockReason = gate.BlockReason;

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
        var statuses = this.GetCachedCombatBackendStatuses();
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

    private CombatBackendKind? inspectedCombatBackend;
    private bool combatMatrixReadyOnly;
    private long combatMatrixDrawFrames;

    private void DrawCombatBackendCompatibilitySummary()
    {
        this.combatMatrixDrawFrames++;
        var statuses = this.GetCachedCombatBackendStatuses();
        var ready = statuses.Count(s => s.Available);
        ImGui.Spacing();
        ImGui.TextColored(DashboardAccent, "Combat matrix");
        ImGui.TextWrapped($"{ready} / {statuses.Count} backends ready. Configured engine: {this.GetCombatEngineDisplayName(this.configuration.CombatEngine)}");
        ImGui.TextWrapped("Readiness checks integration availability; it does not mean a backend is currently fighting.");
        ImGui.Checkbox("Ready only##combatMatrix", ref this.combatMatrixReadyOnly);
        ImGui.SameLine();
        if (ImGui.SmallButton("Refresh##combatMatrix")) this.lastBackendStatusRefreshUtc = DateTime.MinValue;
        var visible = statuses.Where(s => !this.combatMatrixReadyOnly || s.Available).ToArray();
        if (visible.Length == 0)
        {
            ImGui.TextWrapped("No ready backends. Clear Ready only to inspect installation and integration details.");
            return;
        }
        if (!visible.Any(s => s.Kind == this.inspectedCombatBackend)) this.inspectedCombatBackend = visible[0].Kind;
        if (ImGui.BeginTable("combatMatrix", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp))
        {
            try
            {
                ImGui.TableSetupColumn("Backend", ImGuiTableColumnFlags.WidthStretch, 1.4f);
                ImGui.TableSetupColumn("Readiness", ImGuiTableColumnFlags.WidthFixed, 100f);
                ImGui.TableSetupColumn("Version", ImGuiTableColumnFlags.WidthStretch, 1f);
                ImGui.TableHeadersRow();
                foreach (var status in visible)
                {
                    ImGui.PushID((int)status.Kind);
                    ImGui.TableNextRow( ImGuiTableRowFlags.None, 32f);
                    ImGui.TableSetColumnIndex(0);
                    if (ImGui.Selectable(status.DisplayName, this.inspectedCombatBackend == status.Kind)) this.inspectedCombatBackend = status.Kind;
                    ImGui.TableSetColumnIndex(1);
                    ImGui.TextColored(status.Available ? new Vector4(.44f,.86f,.58f,1) : DashboardMuted,
                        status.Available ? "Ready" : status.Installation is not null ? "Not ready" : "Unavailable");
                    ImGui.TableSetColumnIndex(2);
                    ImGui.TextUnformatted(status.Installation?.EffectiveVersion?.ToString() ?? (status.Kind == CombatBackendKind.InternalTactical ? "Built in" : "Not detected"));
                    ImGui.PopID();
                }
            }
            finally { ImGui.EndTable(); }
        }
        var selected = visible.First(s => s.Kind == this.inspectedCombatBackend);
        ImGui.Spacing();
        ImGui.TextColored(DashboardAccent, selected.DisplayName);
        ImGui.TextWrapped(selected.Summary);
        var capabilities = CombatBackendCompatibilityService.FormatCapabilities(selected.Capabilities);
        if (!string.IsNullOrWhiteSpace(capabilities)) ImGui.TextWrapped($"Capabilities: {capabilities}");
        if (selected.Installation is { } installation) ImGui.TextWrapped($"Installation: {installation.DisplayName} {installation.EffectiveVersion}");
        foreach (var note in selected.Notes) ImGui.TextWrapped($"• {note}");
        ImGui.TextColored(DashboardMuted, "Choose the combat backend above to change the configured engine.");
    }

    private CombatSessionSnapshot BuildCombatSessionSnapshot(FateInteractionState interaction)
        => this.combatCoordinator.BuildSessionSnapshot(
            interaction.BossModCombatActive,
            interaction.WrathComboCombatActive,
            interaction.RotationSolverCombatActive,
            interaction.NativeCombatActive);
}
