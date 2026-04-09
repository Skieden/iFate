using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using iFate;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const double RotationSolverCombatRetrySeconds = 2d;
    private const double RotationSolverCombatReleaseDelaySeconds = 10d;

    private string BuildRotationSolverCombatEngineSummary()
    {
        var releasePolicy = this.configuration.RotationSolverKeepAutoAfterRelease
            ? "leaves Auto on after a normal handoff release"
            : "sends Off when the handoff clears";
        return $"Rotation Solver Reborn handoff on (switches to Auto during a FATE, then {releasePolicy}).";
    }

    private void DrawRotationSolverEngineSettings()
    {
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Rotation Solver Reborn");

        var available = this.rotationSolverIpc.IsAvailable();
        ImGui.TextColored(
            available ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.42f, 0.42f, 1f),
            available
                ? "Rotation Solver Reborn IPC is available for combat handoff."
                : "Rotation Solver Reborn was not detected or its IPC is not ready; combat handoff will stay manual until it is loaded.");

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "This backend does not expose lease-based control like Wrath Combo. iFate switches Rotation Solver Reborn to Auto when combat starts and can either leave Auto on after a normal release or send Off immediately.");

        var keepAutoAfterRelease = this.configuration.RotationSolverKeepAutoAfterRelease;
        if (ImGui.Checkbox("Keep Auto mode after normal release", ref keepAutoAfterRelease))
        {
            this.configuration.RotationSolverKeepAutoAfterRelease = keepAutoAfterRelease;
            this.configuration.Save();
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "Switching to BossMod or Wrath Combo, or unloading iFate, still sends Off so Rotation Solver does not overlap another combat backend.");

        if (this.activeFateInteraction is { RotationSolverCombatActive: true } interactionState)
        {
            ImGui.TextColored(new Vector4(0.95f, 0.72f, 0.38f, 1f), $"Active handoff: {interactionState.FateName}");
            ImGui.TextWrapped(this.BuildRotationSolverCombatDetail(interactionState));
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "iFate still owns routing, landing, prompt handling, level sync, and nearby event interaction. Rotation Solver Reborn only takes over once the arrival flow is clear enough for combat.");
    }

    private bool ShouldUseRotationSolverCombatEngine(FateInteractionState interaction, bool allowOverride = false)
        => this.ShouldUseRotationSolverCombatEngine(interaction, liveFate: null, allowOverride);

    private bool ShouldUseRotationSolverCombatEngine(FateInteractionState interaction, IFate? liveFate, bool allowOverride = false)
        => (allowOverride
            || this.configuration.CombatEngine == CombatEngineKind.RotationSolverReborn
            || this.configuration.CombatEngine == CombatEngineKind.AdaptiveHybrid)
            && (interaction.Behavior is FateBehaviorType.GenericCombat or FateBehaviorType.BossCombat or FateBehaviorType.DefenseObjective
                || this.HasRotationSolverCombatEvidence(interaction, liveFate));

    private bool HasRotationSolverCombatEvidence(FateInteractionState interaction, IFate? liveFate)
    {
        if (liveFate is null || !this.condition[ConditionFlag.InCombat])
        {
            return false;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return false;
        }

        return this.GetCurrentFateBattleTarget(liveFate) is not null
            || this.GetNearbyFateBattleTargets(liveFate, localPlayer.Position).Count > 0;
    }

    private bool TryActivateRotationSolverCombat(FateInteractionState interaction, IFate? liveFate, bool preferNpcInteraction, bool allowOverride = false)
    {
        if (liveFate is null)
        {
            return false;
        }

        if (!this.ShouldUseRotationSolverCombatEngine(interaction, liveFate, allowOverride))
        {
            this.LogRotationSolverStatus(interaction, $"Rotation Solver Reborn is waiting for {interaction.FateName}; the encounter is not yet classified as combat and no live combat target has been observed.", warning: false);
            return false;
        }

        if (interaction.RotationSolverCombatActive
            || interaction.BossModCombatActive
            || interaction.WrathComboCombatActive
            || interaction.NativeCombatActive)
        {
            return false;
        }

        if (this.IsAnyFateDialogOpen())
        {
            this.LogRotationSolverStatus(interaction, $"Rotation Solver Reborn is waiting for {interaction.FateName}; a FATE dialog is still open.", warning: false);
            return false;
        }

        if ((DateTime.UtcNow - interaction.LastRotationSolverHandoffAttemptUtc).TotalSeconds < RotationSolverCombatRetrySeconds)
        {
            return false;
        }

        if (this.configuration.AutoLevelSyncAtFates
            && !interaction.LevelSyncCompleted
            && interaction.LevelSyncAttempts < FateLevelSyncMaxAttempts)
        {
            this.LogRotationSolverStatus(interaction, $"Rotation Solver Reborn is waiting for level sync at {interaction.FateName}.", warning: false);
            return false;
        }

        if (preferNpcInteraction
            && this.configuration.AutoInteractFateTargets
            && interaction.WorldInteractionAttempts == 0
            && interaction.UiActionCount == 0)
        {
            this.LogRotationSolverStatus(interaction, $"Rotation Solver Reborn is waiting for NPC or object interaction at {interaction.FateName}.", warning: false);
            return false;
        }

        interaction.LastRotationSolverHandoffAttemptUtc = DateTime.UtcNow;
        if (!this.rotationSolverIpc.IsAvailable())
        {
            this.LogRotationSolverStatus(interaction, "Rotation Solver Reborn is not available; combat handoff is waiting.", warning: true);
            return false;
        }

        if (!this.rotationSolverIpc.TrySetAutoMode())
        {
            this.LogRotationSolverStatus(interaction, $"Rotation Solver Reborn did not accept Auto mode for {interaction.FateName}; combat handoff is waiting.", warning: true);
            return false;
        }

        interaction.RotationSolverCombatActive = true;
        interaction.RotationSolverActivatedUtc = DateTime.UtcNow;
        interaction.LastRotationSolverLiveFateUtc = liveFate is null ? DateTime.MinValue : DateTime.UtcNow;
        interaction.LastRotationSolverStatusUtc = DateTime.MinValue;

        this.SetRouteActionStatus(
            $"Rotation Solver Reborn is handling combat for {interaction.FateName} in Auto mode.",
            new Vector4(0.44f, 0.86f, 0.58f, 1f));
        this.pluginLog?.Information("Rotation Solver Reborn handoff armed for {FateName}.", interaction.FateName);
        return true;
    }

    private void ProcessRotationSolverCombatSession(FateInteractionState interaction, IFate? liveFate)
    {
        if (!interaction.RotationSolverCombatActive)
        {
            return;
        }

        var bossModFallbackActive = interaction.SuppressBossModForCurrentEncounter
            && this.configuration.CombatEngine == CombatEngineKind.BossModReborn;
        if (!bossModFallbackActive
            && this.configuration.CombatEngine is not CombatEngineKind.RotationSolverReborn and not CombatEngineKind.AdaptiveHybrid)
        {
            this.StopRotationSolverCombatSession(interaction, "Rotation Solver Reborn combat handoff released.", clearInteraction: false);
            return;
        }

        if (!this.rotationSolverIpc.IsAvailable())
        {
            this.StopRotationSolverCombatSession(interaction, "Rotation Solver Reborn became unavailable; combat handoff released.", clearInteraction: false);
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
            interaction.LastRotationSolverLiveFateUtc = DateTime.UtcNow;
            this.ProcessSharedCombatMobility(interaction, liveFate, CombatEngineKind.RotationSolverReborn);
        }
        else if (!this.condition[ConditionFlag.InCombat]
            && !this.IsAnyFateDialogOpen()
            && interaction.LastRotationSolverLiveFateUtc != DateTime.MinValue
            && (DateTime.UtcNow - interaction.LastRotationSolverLiveFateUtc).TotalSeconds >= RotationSolverCombatReleaseDelaySeconds)
        {
            this.StopRotationSolverCombatSession(interaction, $"Rotation Solver Reborn handoff cleared for {interaction.FateName}; the FATE is no longer active.", clearInteraction: true);
            return;
        }

        if ((DateTime.UtcNow - interaction.LastRotationSolverStatusUtc).TotalSeconds < 5d)
        {
            return;
        }

        interaction.LastRotationSolverStatusUtc = DateTime.UtcNow;
        this.pluginLog?.Information(this.BuildRotationSolverCombatDetail(interaction));
    }

    private void StopRotationSolverCombatSession(FateInteractionState interaction, string? statusMessage, bool clearInteraction)
    {
        if (!interaction.RotationSolverCombatActive)
        {
            if (clearInteraction && ReferenceEquals(this.activeFateInteraction, interaction))
            {
                this.FinalizeCombatLearningAttempt(interaction, completed: false, DateTime.UtcNow);
                this.ReleaseActiveFateInteractionReference(interaction);
            }

            return;
        }

        if (this.ShouldDisableRotationSolverOnRelease(clearInteraction))
        {
            _ = this.rotationSolverIpc.TrySetOffMode();
        }

        interaction.RotationSolverCombatActive = false;
        interaction.RotationSolverActivatedUtc = DateTime.MinValue;
        interaction.LastRotationSolverStatusUtc = DateTime.MinValue;
        interaction.LastRotationSolverLiveFateUtc = DateTime.MinValue;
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

    private string BuildRotationSolverCombatDetail(FateInteractionState interaction)
    {
        var releasePolicy = this.configuration.RotationSolverKeepAutoAfterRelease
            ? "Auto can stay on after a normal finish, but iFate still sends Off if you swap backends or unload."
            : "iFate will turn Auto back off when the handoff ends.";
        var learningSuffix = string.IsNullOrWhiteSpace(interaction.LearnedCombatLabel)
            ? string.Empty
            : $" Read so far: {interaction.LearnedCombatLabel}. {interaction.LearnedCombatDetail}";
        return $"Rotation Solver is taking point for {interaction.FateName} in Auto. {releasePolicy}{learningSuffix}{this.BuildSharedCombatMobilityDetailSuffix(interaction)}";
    }

    private bool ShouldDisableRotationSolverOnRelease(bool clearInteraction)
    {
        if (!clearInteraction)
        {
            return true;
        }

        return this.configuration.CombatEngine != CombatEngineKind.RotationSolverReborn
            || !this.configuration.RotationSolverKeepAutoAfterRelease;
    }

    private void LogRotationSolverStatus(FateInteractionState interaction, string message, bool warning)
    {
        if ((DateTime.UtcNow - interaction.LastRotationSolverStatusUtc).TotalSeconds < 5d)
        {
            return;
        }

        interaction.LastRotationSolverStatusUtc = DateTime.UtcNow;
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
