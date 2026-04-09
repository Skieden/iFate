using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using iFate;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const double WrathComboCombatRetrySeconds = 2d;
    private const double WrathComboCombatReleaseDelaySeconds = 10d;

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
        => (allowOverride
            || this.configuration.CombatEngine == CombatEngineKind.WrathCombo
            || this.configuration.CombatEngine == CombatEngineKind.AdaptiveHybrid)
            && interaction.Behavior is FateBehaviorType.GenericCombat or FateBehaviorType.BossCombat or FateBehaviorType.DefenseObjective;

    private bool TryActivateWrathComboCombat(FateInteractionState interaction, IFate? liveFate, bool preferNpcInteraction, bool allowOverride = false)
    {
        if (liveFate is null
            || !this.ShouldUseWrathComboCombatEngine(interaction, allowOverride)
            || interaction.WrathComboCombatActive
            || interaction.BossModCombatActive
            || interaction.RotationSolverCombatActive
            || interaction.NativeCombatActive
            || this.IsAnyFateDialogOpen())
        {
            return false;
        }

        if ((DateTime.UtcNow - interaction.LastWrathComboHandoffAttemptUtc).TotalSeconds < WrathComboCombatRetrySeconds)
        {
            return false;
        }

        if (this.configuration.AutoLevelSyncAtFates
            && !interaction.LevelSyncCompleted
            && interaction.LevelSyncAttempts < FateLevelSyncMaxAttempts)
        {
            return false;
        }

        if (preferNpcInteraction
            && this.configuration.AutoInteractFateTargets
            && interaction.WorldInteractionAttempts == 0
            && interaction.UiActionCount == 0)
        {
            return false;
        }

        interaction.LastWrathComboHandoffAttemptUtc = DateTime.UtcNow;
        if (!this.wrathComboIpc.IsAvailable())
        {
            this.LogWrathComboStatus(interaction, "Wrath Combo is not available; combat handoff is waiting.", warning: true);
            return false;
        }

        if (!this.wrathComboIpc.TryRegisterForLease(out var lease))
        {
            this.LogWrathComboStatus(interaction, "Wrath Combo did not grant a control lease yet; combat handoff is waiting.", warning: true);
            return false;
        }

        var learnedOnlyAttackInCombat = interaction.LearnedOnlyAttackInCombat;
        var onlyAttackInCombat = this.configuration.WrathComboOnlyAttackInCombat || learnedOnlyAttackInCombat;
        var profileReady = this.wrathComboIpc.TrySetConfigBool(lease, "FATEPriority", true)
            && this.wrathComboIpc.TrySetConfigBool(lease, "BypassFATE", false)
            && this.wrathComboIpc.TrySetConfigBool(lease, "IncludeNPCs", this.configuration.WrathComboIncludeNpcs)
            && this.wrathComboIpc.TrySetConfigBool(lease, "OnlyAttackInCombat", onlyAttackInCombat);
        var autoRotationReady = this.wrathComboIpc.TrySetAutoRotationState(lease, enabled: true);
        var currentJobReady = this.wrathComboIpc.TrySetCurrentJobAutoRotationReady(lease);
        if (!profileReady || !autoRotationReady || !currentJobReady)
        {
            _ = this.wrathComboIpc.TryReleaseControl(lease);
            this.LogWrathComboStatus(
                interaction,
                $"Wrath Combo handoff failed for {interaction.FateName}; profile ready={profileReady}, auto rotation={autoRotationReady}, current job ready={currentJobReady}.",
                warning: true);
            return false;
        }

        interaction.WrathComboLease = lease;
        interaction.WrathComboCombatActive = true;
        interaction.WrathComboActivatedUtc = DateTime.UtcNow;
        interaction.LastWrathComboLiveFateUtc = liveFate is null ? DateTime.MinValue : DateTime.UtcNow;
        interaction.LastWrathComboStatusUtc = DateTime.MinValue;

        this.SetRouteActionStatus(
            $"Wrath Combo is handling combat for {interaction.FateName} with FATE priority.",
            new Vector4(0.44f, 0.86f, 0.58f, 1f));
        this.pluginLog?.Information(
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

        var bossModFallbackActive = interaction.SuppressBossModForCurrentEncounter
            && this.configuration.CombatEngine == CombatEngineKind.BossModReborn;
        if (!bossModFallbackActive
            && this.configuration.CombatEngine is not CombatEngineKind.WrathCombo and not CombatEngineKind.AdaptiveHybrid)
        {
            this.StopWrathComboCombatSession(interaction, "Wrath Combo combat handoff released.", clearInteraction: false);
            return;
        }

        if (!this.wrathComboIpc.IsAvailable())
        {
            this.StopWrathComboCombatSession(interaction, "Wrath Combo became unavailable; combat handoff released.", clearInteraction: false);
            return;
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
            this.ProcessSharedCombatMobility(interaction, liveFate, CombatEngineKind.WrathCombo);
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

    private void StopWrathComboCombatSession(FateInteractionState interaction, string? statusMessage, bool clearInteraction)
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
        if ((DateTime.UtcNow - interaction.LastWrathComboStatusUtc).TotalSeconds < 5d)
        {
            return;
        }

        interaction.LastWrathComboStatusUtc = DateTime.UtcNow;
        if (warning)
        {
            this.pluginLog?.Warning(message);
        }
        else
        {
            this.pluginLog?.Information(message);
        }
    }
}
