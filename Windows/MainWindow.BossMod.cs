using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using iFate;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const double BossModCombatRetrySeconds = 2d;
    private const double BossModCombatReleaseDelaySeconds = 10d;
    private const double BossModMissingModuleFallbackSeconds = 8d;

    private string BuildBossModCombatEngineSummary()
    {
        var presetName = this.GetConfiguredBossModPresetName();
        var presetSummary = string.IsNullOrWhiteSpace(presetName) ? "BossMod Reborn handoff on" : $"BossMod Reborn handoff on ({presetName})";
        if (string.IsNullOrWhiteSpace(this.configuration.BossModAiPresetName))
        {
            return presetSummary + ".";
        }

        return $"{presetSummary}, AI preset {this.configuration.BossModAiPresetName.Trim()}.";
    }

    private void DrawBossModEngineSettings()
    {
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "BossMod Reborn");

        var available = this.bossModIpc.IsAvailable();
        ImGui.TextColored(
            available ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.42f, 0.42f, 1f),
            available
                ? "BossMod Reborn IPC is available for combat handoff."
                : "BossMod Reborn was not detected; combat handoff will stay manual until it is loaded.");

        var presetName = this.configuration.BossModCombatPresetName ?? string.Empty;
        if (ImGui.InputText("BossMod preset (optional)", ref presetName, 100))
        {
            this.configuration.BossModCombatPresetName = presetName.Trim();
            this.configuration.Save();
        }

        var aiPresetName = this.configuration.BossModAiPresetName ?? string.Empty;
        if (ImGui.InputText("BossMod AI preset (optional)", ref aiPresetName, 100))
        {
            this.configuration.BossModAiPresetName = aiPresetName.Trim();
            this.configuration.Save();
        }

        if (this.activeFateInteraction is { BossModCombatActive: true } interactionState)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.80f, 0.95f, 1f), $"Active handoff: {interactionState.FateName}");
            ImGui.TextWrapped(this.BuildBossModCombatDetail(interactionState));
        }
        else if (available)
        {
            if (this.bossModIpc.TryGetActivePreset(out var activePreset) && !string.IsNullOrWhiteSpace(activePreset))
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Current BossMod preset: {activePreset}");
            }

            if (this.bossModIpc.TryGetAiPreset(out var activeAiPreset) && !string.IsNullOrWhiteSpace(activeAiPreset))
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Current BossMod AI preset: {activeAiPreset}");
            }
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "iFate still owns routing, landing, prompt handling, level sync, and nearby event interaction. BossMod Reborn only takes over once the arrival flow is clear enough for combat.");
    }

    private string GetConfiguredBossModPresetName()
        => this.configuration.BossModCombatPresetName?.Trim() ?? string.Empty;

    private bool ShouldUseBossModCombatEngine(FateInteractionState interaction)
        => !interaction.SuppressBossModForCurrentEncounter
            && (this.configuration.CombatEngine == CombatEngineKind.BossModReborn
            || this.configuration.CombatEngine == CombatEngineKind.AdaptiveHybrid)
            && interaction.Behavior is FateBehaviorType.GenericCombat or FateBehaviorType.BossCombat or FateBehaviorType.DefenseObjective;

    private bool TryActivateBossModCombat(FateInteractionState interaction, IFate? liveFate, bool preferNpcInteraction)
    {
        if (liveFate is null
            || !this.ShouldUseBossModCombatEngine(interaction)
            || interaction.BossModCombatActive
            || interaction.WrathComboCombatActive
            || interaction.RotationSolverCombatActive
            || interaction.NativeCombatActive
            || this.IsAnyFateDialogOpen())
        {
            return false;
        }

        if ((DateTime.UtcNow - interaction.LastBossModHandoffAttemptUtc).TotalSeconds < BossModCombatRetrySeconds)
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

        interaction.LastBossModHandoffAttemptUtc = DateTime.UtcNow;
        if (!this.bossModIpc.IsAvailable())
        {
            this.LogBossModStatus(interaction, "BossMod Reborn is not available; combat handoff is waiting.", warning: true);
            return false;
        }

        var desiredPreset = this.GetConfiguredBossModPresetName();
        var desiredAiPreset = this.configuration.BossModAiPresetName?.Trim() ?? string.Empty;

        interaction.BossModOriginalPresetKnown = this.bossModIpc.TryGetActivePreset(out var originalPreset);
        interaction.BossModOriginalPresetName = originalPreset ?? string.Empty;
        interaction.BossModOriginalAiPresetKnown = this.bossModIpc.TryGetAiPreset(out var originalAiPreset);
        interaction.BossModOriginalAiPresetName = originalAiPreset ?? string.Empty;

        var presetReady = true;
        if (!string.IsNullOrWhiteSpace(desiredPreset)
            && !string.Equals(originalPreset, desiredPreset, StringComparison.OrdinalIgnoreCase))
        {
            presetReady = this.bossModIpc.TrySetActivePreset(desiredPreset);
        }

        var aiReady = true;
        if (!string.IsNullOrWhiteSpace(desiredAiPreset)
            && !string.Equals(originalAiPreset, desiredAiPreset, StringComparison.OrdinalIgnoreCase))
        {
            aiReady = this.bossModIpc.TrySetAiPreset(desiredAiPreset);
        }

        if (!presetReady || !aiReady)
        {
            this.LogBossModStatus(
                interaction,
                $"BossMod Reborn handoff failed for {interaction.FateName}; preset '{(string.IsNullOrWhiteSpace(desiredPreset) ? "<keep current>" : desiredPreset)}' ready={presetReady}, ai preset '{(string.IsNullOrWhiteSpace(desiredAiPreset) ? "<keep current>" : desiredAiPreset)}' ready={aiReady}.",
                warning: true);
            return false;
        }

        interaction.BossModDesiredPresetName = desiredPreset;
        interaction.BossModDesiredAiPresetName = desiredAiPreset;
        interaction.BossModCombatActive = true;
        interaction.BossModActivatedUtc = DateTime.UtcNow;
        interaction.LastBossModLiveFateUtc = liveFate is null ? DateTime.MinValue : DateTime.UtcNow;
        interaction.LastBossModStatusUtc = DateTime.MinValue;

        var handoffMessage = string.IsNullOrWhiteSpace(desiredPreset)
            ? string.IsNullOrWhiteSpace(desiredAiPreset)
                ? $"BossMod Reborn is handling combat for {interaction.FateName}."
                : $"BossMod Reborn is handling combat for {interaction.FateName} with AI preset {desiredAiPreset}."
            : string.IsNullOrWhiteSpace(desiredAiPreset)
                ? $"BossMod Reborn is handling combat for {interaction.FateName} via {desiredPreset}."
                : $"BossMod Reborn is handling combat for {interaction.FateName} via {desiredPreset} + {desiredAiPreset}.";
        this.SetRouteActionStatus(handoffMessage, new Vector4(0.44f, 0.86f, 0.58f, 1f));
        this.pluginLog?.Information(
            "BossMod Reborn handoff armed for {FateName}; preset={Preset}, aiPreset={AiPreset}",
            interaction.FateName,
            desiredPreset,
            string.IsNullOrWhiteSpace(desiredAiPreset) ? "<none>" : desiredAiPreset);
        return true;
    }

    private void ProcessBossModCombatSession(FateInteractionState interaction, IFate? liveFate)
    {
        if (!interaction.BossModCombatActive)
        {
            return;
        }

        if (this.configuration.CombatEngine is not CombatEngineKind.BossModReborn and not CombatEngineKind.AdaptiveHybrid)
        {
            this.StopBossModCombatSession(interaction, "BossMod Reborn combat handoff released.", clearInteraction: false);
            return;
        }

        if (!this.bossModIpc.IsAvailable())
        {
            this.StopBossModCombatSession(interaction, "BossMod Reborn became unavailable; combat handoff released.", clearInteraction: false);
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
            interaction.LastBossModLiveFateUtc = DateTime.UtcNow;

            var moduleName = this.bossModIpc.TryGetActiveModuleName(out var activeModuleName) ? activeModuleName : string.Empty;
            var hasActiveModule = this.bossModIpc.TryHasActiveModule(out var activeModule) ? activeModule : !string.IsNullOrWhiteSpace(moduleName);
            if (!hasActiveModule
                && !this.condition[ConditionFlag.InCombat]
                && interaction.BossModActivatedUtc != DateTime.MinValue
                && (DateTime.UtcNow - interaction.BossModActivatedUtc).TotalSeconds >= BossModMissingModuleFallbackSeconds)
            {
                interaction.SuppressBossModForCurrentEncounter = true;
                this.pluginLog?.Warning(
                    "BossMod Reborn never reported an active module for {FateName}; suppressing BossMod for this encounter and trying a fallback engine.",
                    interaction.FateName);
                this.StopBossModCombatSession(interaction, statusMessage: null, clearInteraction: false);

                if (this.TryActivateConfiguredCombatEngine(interaction, liveFate, preferNpcInteraction: false))
                {
                    return;
                }

                var fallbackFailureMessage = $"BossMod Reborn never found an active combat module for {interaction.FateName}, and no fallback combat engine was ready.";
                this.SetRouteActionStatus(fallbackFailureMessage, new Vector4(0.92f, 0.42f, 0.42f, 1f));
                this.pluginLog?.Warning(fallbackFailureMessage);
                return;
            }

            this.ProcessSharedCombatMobility(interaction, liveFate, CombatEngineKind.BossModReborn);
        }
        else if (!this.condition[ConditionFlag.InCombat]
            && !this.IsAnyFateDialogOpen()
            && interaction.LastBossModLiveFateUtc != DateTime.MinValue
            && (DateTime.UtcNow - interaction.LastBossModLiveFateUtc).TotalSeconds >= BossModCombatReleaseDelaySeconds)
        {
            this.StopBossModCombatSession(interaction, $"BossMod Reborn handoff cleared for {interaction.FateName}; the FATE is no longer active.", clearInteraction: true);
            return;
        }

        if ((DateTime.UtcNow - interaction.LastBossModStatusUtc).TotalSeconds < 5d)
        {
            return;
        }

        interaction.LastBossModStatusUtc = DateTime.UtcNow;
        this.pluginLog?.Information(this.BuildBossModCombatDetail(interaction));
    }

    private void StopBossModCombatSession(FateInteractionState interaction, string? statusMessage, bool clearInteraction)
    {
        if (!interaction.BossModCombatActive)
        {
            if (clearInteraction && ReferenceEquals(this.activeFateInteraction, interaction))
            {
                this.FinalizeCombatLearningAttempt(interaction, completed: false, DateTime.UtcNow);
                this.ReleaseActiveFateInteractionReference(interaction);
            }

            return;
        }

        if (interaction.BossModOriginalPresetKnown)
        {
            if (string.IsNullOrWhiteSpace(interaction.BossModOriginalPresetName))
            {
                _ = this.bossModIpc.TryClearActivePreset();
            }
            else
            {
                _ = this.bossModIpc.TrySetActivePreset(interaction.BossModOriginalPresetName);
            }
        }

        if (interaction.BossModOriginalAiPresetKnown)
        {
            if (string.IsNullOrWhiteSpace(interaction.BossModOriginalAiPresetName))
            {
                _ = this.bossModIpc.TryClearAiPreset();
            }
            else
            {
                _ = this.bossModIpc.TrySetAiPreset(interaction.BossModOriginalAiPresetName);
            }
        }

        interaction.BossModCombatActive = false;
        interaction.BossModDesiredPresetName = string.Empty;
        interaction.BossModDesiredAiPresetName = string.Empty;
        interaction.BossModActivatedUtc = DateTime.MinValue;
        interaction.LastBossModStatusUtc = DateTime.MinValue;
        interaction.LastBossModLiveFateUtc = DateTime.MinValue;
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

    private string BuildBossModCombatDetail(FateInteractionState interaction)
    {
        var activePreset = this.bossModIpc.TryGetActivePreset(out var preset) ? preset : interaction.BossModDesiredPresetName;
        var activeAiPreset = this.bossModIpc.TryGetAiPreset(out var aiPreset) ? aiPreset : interaction.BossModDesiredAiPresetName;
        var moduleName = this.bossModIpc.TryGetActiveModuleName(out var activeModuleName) ? activeModuleName : string.Empty;
        var hasActiveModule = this.bossModIpc.TryHasActiveModule(out var activeModule) ? activeModule : !string.IsNullOrWhiteSpace(moduleName);

        var detail = string.IsNullOrWhiteSpace(activePreset)
            ? $"BossMod is taking point for {interaction.FateName}."
            : $"BossMod is taking point for {interaction.FateName} with preset {activePreset}.";

        if (!string.IsNullOrWhiteSpace(activeAiPreset))
        {
            detail += $" AI preset: {activeAiPreset}.";
        }

        if (!string.IsNullOrWhiteSpace(moduleName))
        {
            detail += $" Active module: {moduleName}.";
        }
        else if (!hasActiveModule)
        {
            detail += " BossMod is not reporting an active combat module yet.";
        }

        if (!string.IsNullOrWhiteSpace(interaction.LearnedCombatLabel))
        {
            detail += $" Read so far: {interaction.LearnedCombatLabel}. {interaction.LearnedCombatDetail}";
        }

        detail += this.BuildSharedCombatMobilityDetailSuffix(interaction);

        return detail;
    }

    private void LogBossModStatus(FateInteractionState interaction, string message, bool warning)
    {
        if ((DateTime.UtcNow - interaction.LastBossModStatusUtc).TotalSeconds < 5d)
        {
            return;
        }

        interaction.LastBossModStatusUtc = DateTime.UtcNow;
        if (warning)
        {
            this.pluginLog?.Warning(message);
        }
        else
        {
            this.pluginLog?.Information(message);
        }
    }

    private bool TryActivateBossModFallbackCombat(FateInteractionState interaction, IFate liveFate, bool preferNpcInteraction)
    {
        if (this.TryActivateNativeCombat(interaction, liveFate, preferNpcInteraction, allowOverride: true))
        {
            this.pluginLog?.Information("BossMod fallback selected iFate Internal for {FateName} after no active module was reported.", interaction.FateName);
            return true;
        }

        if (!this.ShouldHoldLeaseFreeCombatActivation(interaction, CombatEngineKind.RotationSolverReborn)
            && this.TryActivateRotationSolverCombat(interaction, liveFate, preferNpcInteraction, allowOverride: true))
        {
            this.pluginLog?.Information("BossMod fallback selected Rotation Solver Reborn for {FateName} after no active module was reported.", interaction.FateName);
            return true;
        }

        if (this.TryActivateWrathComboCombat(interaction, liveFate, preferNpcInteraction, allowOverride: true))
        {
            this.pluginLog?.Information("BossMod fallback selected Wrath Combo for {FateName} after no active module was reported.", interaction.FateName);
            return true;
        }

        return false;
    }
}
