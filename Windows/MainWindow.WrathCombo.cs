using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using iFate;
using iFate.Services.Combat;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const double WrathComboCombatRetrySeconds = 2d;
    private const double WrathComboCombatReleaseDelaySeconds = 10d;
    private DateTime lastWrathComboGlobalAttemptUtc = DateTime.MinValue;

    private string BuildWrathComboCombatEngineSummary()
    {
        var policy = this.configuration.WrathComboOnlyAttackInCombat
            ? "attack only in combat"
            : "can pull before combat";
        var npcPolicy = this.configuration.WrathComboIncludeNpcs ? "NPCs included" : "NPCs excluded";
        return $"Wrath Combo handoff on (FATE priority, {npcPolicy.ToLowerInvariant()}, {policy}).";
    }

    private void DrawWrathComboEngineSettings()
    {
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Wrath Combo");

        var available = this.wrathComboIpc.IsAvailable();
        ImGui.TextColored(
            available ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.42f, 0.42f, 1f),
            available
                ? "Wrath Combo IPC is available for combat handoff."
                : "Wrath Combo was not detected or its IPC is not ready; combat handoff will stay manual until it is loaded.");

        var includeNpcs = this.configuration.WrathComboIncludeNpcs;
        if (ImGui.Checkbox("Include FATE NPC targets", ref includeNpcs))
        {
            this.configuration.WrathComboIncludeNpcs = includeNpcs;
            this.configuration.Save();
        }

        var onlyAttackInCombat = this.configuration.WrathComboOnlyAttackInCombat;
        if (ImGui.Checkbox("Only attack while already in combat", ref onlyAttackInCombat))
        {
            this.configuration.WrathComboOnlyAttackInCombat = onlyAttackInCombat;
            this.configuration.Save();
        }

        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "iFate forces Wrath Combo FATE priority on while the lease is active and releases that lease when the encounter ends.");

        if (this.activeFateInteraction is { WrathComboCombatActive: true } interactionState)
        {
            ImGui.TextColored(new Vector4(0.95f, 0.72f, 0.38f, 1f), $"Active handoff: {interactionState.FateName}");
            ImGui.TextWrapped(this.BuildWrathComboCombatDetail(interactionState));
        }
        else if (available)
        {
            if (this.wrathComboIpc.TryGetAutoRotationState(out var autoRotationEnabled))
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Current Wrath autorotation: {(autoRotationEnabled ? "enabled" : "disabled")}");
            }

            if (this.wrathComboIpc.TryIsCurrentJobAutoRotationReady(out var currentJobReady))
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Current job ready: {(currentJobReady ? "yes" : "no")}");
            }
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "iFate still owns routing, landing, prompt handling, level sync, and nearby event interaction. Wrath Combo only takes over once the arrival flow is clear enough for combat.");
    }

    private bool ShouldUseWrathComboCombatEngine(FateInteractionState interaction, bool allowOverride = false)
        => this.combatBackendPolicy.ShouldUseBackend(
            this.configuration.CombatEngine,
            CombatBackendKind.WrathCombo,
            interaction.Behavior,
            allowOverride);

    private bool TryActivateWrathComboCombat(FateInteractionState interaction, IFate? liveFate, bool preferNpcInteraction, bool allowOverride = false)
    {
        var now = DateTime.UtcNow;
        if ((now - this.lastWrathComboGlobalAttemptUtc).TotalSeconds < WrathComboCombatRetrySeconds)
        {
            return false;
        }

        if (!this.TryBeginBackendActivation(
            interaction,
            engineName: "Wrath Combo",
            hasLiveFate: liveFate is not null,
            selectedForEncounter: this.ShouldUseWrathComboCombatEngine(interaction, allowOverride),
            backendAlreadyActive: interaction.WrathComboCombatActive,
            anotherBackendActive: interaction.BossModCombatActive || interaction.RotationSolverCombatActive || interaction.NativeCombatActive,
            lastAttemptUtc: interaction.LastWrathComboHandoffAttemptUtc,
            retrySeconds: WrathComboCombatRetrySeconds,
            preferNpcInteraction: preferNpcInteraction,
            recordAttemptUtc: now => interaction.LastWrathComboHandoffAttemptUtc = now,
            logStatus: this.LogWrathComboStatus,
            backendNotSelectedMessage: $"Wrath Combo is not selected for {interaction.FateName}; skipping activation."))
        {
            return false;
        }
        this.lastWrathComboGlobalAttemptUtc = now;

        return this.TryStartBackendActivation(
            isBackendAvailable: this.wrathComboIpc.IsAvailable,
            logStatus: (message, warn) => this.LogWrathComboStatus(interaction, message, warn),
            unavailableMessage: "Wrath Combo is not available; combat handoff is waiting.",
            activateBackend: () => this.TryStartWrathComboCombatSession(interaction, liveFate),
            activationFailureMessage: $"Wrath Combo handoff failed for {interaction.FateName}; combat handoff is waiting.");
    }

    private bool TryStartWrathComboCombatSession(FateInteractionState interaction, IFate? liveFate)
    {
        var learnedOnlyAttackInCombat = interaction.LearnedOnlyAttackInCombat && (liveFate is null || !this.IsFateSyncConfirmed(liveFate));
        var onlyAttackInCombat = this.configuration.WrathComboOnlyAttackInCombat || learnedOnlyAttackInCombat;
        var startResult = this.wrathComboCombatStart.TryStart(this.configuration.WrathComboIncludeNpcs, onlyAttackInCombat);
        if (!startResult.Started)
        {
            var compatStatuses = this.combatBackendCompatibility.GetBackendStatuses(this.NativeCombat.GetCurrentNativeCombatProfile() is not null, this.NativeCombat.GetCurrentNativeCombatProfile()?.Label);
            var wrathStatus = compatStatuses.FirstOrDefault(status => status.Kind == CombatBackendKind.WrathCombo);
            var compatibilityDetail = wrathStatus is null
                ? string.Empty
                : $" Compatibility snapshot: available={wrathStatus.Available}, summary={wrathStatus.Summary}.";
            if (!string.IsNullOrWhiteSpace(startResult.FailureMessage))
            {
                var detail = startResult.FailureMessage + compatibilityDetail;
                this.LogWrathComboStatus(interaction, detail, warning: true);
            }
            else
            {
                var detail = $"Wrath Combo handoff failed for {interaction.FateName}; profile ready={startResult.ProfileReady}, auto rotation={startResult.AutoRotationReady}, current job ready={startResult.CurrentJobReady}.{compatibilityDetail}";
                this.LogWrathComboStatus(interaction, detail, warning: true);
            }
            return false;
        }

        interaction.WrathComboLease = startResult.Lease;
        this.ApplyBackendStartState(
            interaction,
            movementContext: "MainWindow.WrathCombo (Activate)",
            hasLiveFate: liveFate is not null,
            applyState: startTimes =>
            {
                interaction.WrathComboCombatActive = true;
                interaction.WrathComboActivatedUtc = startTimes.ActivatedUtc;
                interaction.LastWrathComboLiveFateUtc = startTimes.LastLiveFateUtc;
                interaction.LastWrathComboStatusUtc = DateTime.MinValue;
            });

        this.PublishBackendActivationStatus(
            $"Wrath Combo is handling combat for {interaction.FateName} with FATE priority.",
            "Wrath Combo handoff armed for {FateName}; includeNPCs={IncludeNPCs}, onlyAttackInCombat={OnlyAttackInCombat}, adaptiveOnlyAttack={AdaptiveOnlyAttack}, learnedPosture={Posture}",
            interaction.FateName,
            this.configuration.WrathComboIncludeNpcs,
            onlyAttackInCombat,
            learnedOnlyAttackInCombat,
            string.IsNullOrWhiteSpace(interaction.LearnedCombatLabel) ? "calibrating" : interaction.LearnedCombatLabel);
        return true;
    }

    private void ProcessWrathComboCombatSession(FateInteractionState interaction, IFate? liveFate)
    {
        if (!interaction.WrathComboCombatActive)
        {
            return;
        }

        if (!this.combatBackendPolicy.ShouldMaintainBackend(
            this.configuration.CombatEngine,
            CombatBackendKind.WrathCombo,
            interaction.SuppressBossModForCurrentEncounter))
        {
            this.StopWrathComboCombatSession(interaction, "Wrath Combo combat handoff released.", clearInteraction: false);
            return;
        }

        if (!this.wrathComboIpc.IsAvailable())
        {
            this.StopWrathComboCombatSession(interaction, "Wrath Combo became unavailable; combat handoff released.", clearInteraction: false);
            return;
        }

        var jobId=this.objectTable.LocalPlayer?.ClassJob.RowId ?? 0;
        if(jobId!=0 && interaction.RotationProviderJobId!=jobId)
        {
            if(interaction.WrathComboLease is not Guid lease || !this.wrathComboIpc.TrySetCurrentJobAutoRotationReady(lease))
            { this.StopWrathComboCombatSession(interaction,"Waiting for Wrath current-job rotation readiness.",clearInteraction:false); return; }
            interaction.RotationProviderJobId=jobId;
        }

        if (this.configuration.AutoAcceptFateDialogs && liveFate is not null)
        {
            var localPlayer = this.objectTable.LocalPlayer;
            if (localPlayer is not null)
            {
                _ = this.TryHandleFateYesNoPrompt(localPlayer.Position)
                    || this.TryHandleFateSelectStringPrompt(localPlayer.Position)
                    || this.TryHandleFateSelectIconStringPrompt(localPlayer.Position)
                    || this.TryHandleFateTalkPrompt(localPlayer.Position);
            }
        }

        if (liveFate is not null)
        {
            interaction.LastWrathComboLiveFateUtc = DateTime.UtcNow;
            if (this.objectTable.LocalPlayer is { } player)
            {
                var radar=this.BuildCombatRadarSnapshot(interaction,liveFate,player.Position);
                if(radar.Focus is { } focus && this.targetManager.Target?.Address != focus.Target.Address)
                    _=this.NativeCombat.TrySetNativeCombatTarget(focus.Target);
                this.ProcessSharedCombatMobility(interaction,liveFate,CombatEngineKind.WrathCombo,radar:radar);
            }
        }
        else if (!this.condition[ConditionFlag.InCombat]
            && !this.IsAnyFateDialogOpen()
            && interaction.LastWrathComboLiveFateUtc != DateTime.MinValue
            && (DateTime.UtcNow - interaction.LastWrathComboLiveFateUtc).TotalSeconds >= WrathComboCombatReleaseDelaySeconds)
        {
            this.StopWrathComboCombatSession(interaction, $"Wrath Combo handoff cleared for {interaction.FateName}; the FATE is no longer active.", clearInteraction: true);
            return;
        }

        if ((DateTime.UtcNow - interaction.LastWrathComboStatusUtc).TotalSeconds < 5d)
        {
            return;
        }

        interaction.LastWrathComboStatusUtc = DateTime.UtcNow;
        this.pluginLog?.Information(this.BuildWrathComboCombatDetail(interaction));
    }

    internal void StopWrathComboCombatSession(FateInteractionState interaction, string? statusMessage, bool clearInteraction)
    {
        if (!interaction.WrathComboCombatActive)
        {
            if (clearInteraction && ReferenceEquals(this.activeFateInteraction, interaction))
            {
                this.FinalizeCombatLearningAttempt(interaction, completed: false, DateTime.UtcNow);
                this.ReleaseActiveFateInteractionReference(interaction);
            }

            return;
        }
        var activatedUtc = interaction.WrathComboActivatedUtc;

        if (interaction.WrathComboLease is Guid lease && lease != Guid.Empty)
        {
            _ = this.wrathComboIpc.TryReleaseControl(lease);
        }

        interaction.WrathComboCombatActive = false;
        interaction.WrathComboLease = null;
        interaction.WrathComboActivatedUtc = DateTime.MinValue;
        interaction.LastWrathComboStatusUtc = DateTime.MinValue;
        interaction.LastWrathComboLiveFateUtc = DateTime.MinValue;
        this.ResetSharedCombatMobility(interaction, stopMovement: true);
        if (!string.IsNullOrWhiteSpace(statusMessage))
        {
            this.SetRouteActionStatus(statusMessage, new Vector4(0.84f, 0.76f, 0.50f, 1f));
            this.pluginLog?.Information(statusMessage);
        }

        if (clearInteraction && ReferenceEquals(this.activeFateInteraction, interaction))
        {
            this.FinalizeCombatLearningAttempt(interaction, completed: false, DateTime.UtcNow);
            this.ReleaseActiveFateInteractionReference(interaction);
        }
    }

    private string BuildWrathComboCombatDetail(FateInteractionState interaction)
    {
        var autoRotation = this.wrathComboIpc.TryGetAutoRotationState(out var autoRotationEnabled)
            ? (autoRotationEnabled ? "enabled" : "disabled")
            : "unknown";
        var currentJobReady = this.wrathComboIpc.TryIsCurrentJobAutoRotationReady(out var ready)
            ? (ready ? "ready" : "not ready")
            : "unknown";
        var npcPolicy = this.configuration.WrathComboIncludeNpcs ? "NPCs included" : "NPCs excluded";
        var combatPolicy = (this.configuration.WrathComboOnlyAttackInCombat || interaction.LearnedOnlyAttackInCombat)
            ? "attack only in combat"
            : "pull allowed outside combat";
        var learningSuffix = string.IsNullOrWhiteSpace(interaction.LearnedCombatLabel)
            ? string.Empty
            : $" Read so far: {interaction.LearnedCombatLabel}. {interaction.LearnedCombatDetail}";
        return $"Wrath Combo is taking point for {interaction.FateName}. Autorotation is {autoRotation}, this job is {currentJobReady}, and FATE priority stays forced while iFate holds the lease; {npcPolicy}, {combatPolicy}.{learningSuffix}{this.BuildSharedCombatMobilityDetailSuffix(interaction)}";
    }

    private void LogWrathComboStatus(FateInteractionState interaction, string message, bool warning)
    {
        if (!this.TryLogCombatStatus(interaction.LastWrathComboStatusUtc, 5d, message, warning))
        {
            return;
        }

        interaction.LastWrathComboStatusUtc = DateTime.UtcNow;
    }
}
