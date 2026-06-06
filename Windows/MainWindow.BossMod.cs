using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using System.Linq;
using iFate;
using iFate.Services.Combat;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const double BossModCombatRetrySeconds = 2d;
    private const double BossModCombatReleaseDelaySeconds = 10d;
    private const double BossModMissingModuleFallbackSeconds = 8d;

    // Common BossMod preset names (job abbreviations + common presets)
    private static readonly string[] CommonBossModPresets = new[]
    {
        "<Current/None>", // Empty/keep current
        "PLD", "WAR", "DRK", "GNB", // Tanks
        "WHM", "SCH", "AST", "SGE", // Healers
        "MNK", "DRG", "NIN", "SAM", "RPR", "VPR", // Melee
        "BRD", "MCH", "DNC", // Ranged
        "BLM", "SMN", "RDM", "PCT", "BLU", // Casters
        "<Custom>" // Allow manual entry
    };

    // Common BossMod AI presets
    private static readonly string[] CommonBossModAiPresets = new[]
    {
        "<Current/None>", // Empty/keep current
        "Default",
        "Tank",
        "Healer",
        "Melee",
        "Ranged",
        "<Custom>" // Allow manual entry
    };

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

        // Combat Preset dropdown
        var currentPreset = this.configuration.BossModCombatPresetName?.Trim() ?? string.Empty;
        var presetIndex = Array.IndexOf(CommonBossModPresets, currentPreset);
        if (presetIndex < 0) presetIndex = CommonBossModPresets.Length - 1; // "<Custom>"
        if (string.IsNullOrEmpty(currentPreset)) presetIndex = 0; // "<Current/None>"

        var presetDisplay = CommonBossModPresets[presetIndex];
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.BeginCombo("BossMod preset##BossModPresetCombo", presetDisplay))
        {
            for (var i = 0; i < CommonBossModPresets.Length; i++)
            {
                var isSelected = presetIndex == i;
                if (ImGui.Selectable(CommonBossModPresets[i], isSelected))
                {
                    presetIndex = i;
                    if (i == 0) // <Current/None>
                    {
                        this.configuration.BossModCombatPresetName = string.Empty;
                    }
                    else if (i == CommonBossModPresets.Length - 1) // <Custom>
                    {
                        // Keep current value, will show text input below
                    }
                    else
                    {
                        this.configuration.BossModCombatPresetName = CommonBossModPresets[i];
                    }
                    this.configuration.Save();
                }
                if (isSelected) ImGui.SetItemDefaultFocus();
            }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        ImGui.Text("(optional)");

        // Show text input for custom preset
        if (presetIndex == CommonBossModPresets.Length - 1) // <Custom>
        {
            var customPreset = this.configuration.BossModCombatPresetName ?? string.Empty;
            ImGui.SetNextItemWidth(-1f);
            if (ImGui.InputText("BossMod custom preset##BossModPresetCustom", ref customPreset, 100))
            {
                this.configuration.BossModCombatPresetName = customPreset.Trim();
                this.configuration.Save();
            }
        }

        // AI Preset dropdown
        var currentAiPreset = this.configuration.BossModAiPresetName?.Trim() ?? string.Empty;
        var aiPresetIndex = Array.IndexOf(CommonBossModAiPresets, currentAiPreset);
        if (aiPresetIndex < 0) aiPresetIndex = CommonBossModAiPresets.Length - 1; // "<Custom>"
        if (string.IsNullOrEmpty(currentAiPreset)) aiPresetIndex = 0; // "<Current/None>"

        var aiPresetDisplay = CommonBossModAiPresets[aiPresetIndex];
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.BeginCombo("BossMod AI preset##BossModAiPresetCombo", aiPresetDisplay))
        {
            for (var i = 0; i < CommonBossModAiPresets.Length; i++)
            {
                var isSelected = aiPresetIndex == i;
                if (ImGui.Selectable(CommonBossModAiPresets[i], isSelected))
                {
                    aiPresetIndex = i;
                    if (i == 0) // <Current/None>
                    {
                        this.configuration.BossModAiPresetName = string.Empty;
                    }
                    else if (i == CommonBossModAiPresets.Length - 1) // <Custom>
                    {
                        // Keep current value, will show text input below
                    }
                    else
                    {
                        this.configuration.BossModAiPresetName = CommonBossModAiPresets[i];
                    }
                    this.configuration.Save();
                }
                if (isSelected) ImGui.SetItemDefaultFocus();
            }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        ImGui.Text("(optional)");

        // Show text input for custom AI preset
        if (aiPresetIndex == CommonBossModAiPresets.Length - 1) // <Custom>
        {
            var customAiPreset = this.configuration.BossModAiPresetName ?? string.Empty;
            ImGui.SetNextItemWidth(-1f);
            if (ImGui.InputText("BossMod custom AI preset##BossModAiPresetCustom", ref customAiPreset, 100))
            {
                this.configuration.BossModAiPresetName = customAiPreset.Trim();
                this.configuration.Save();
            }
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
            && this.combatBackendPolicy.ShouldUseBackend(
                this.configuration.CombatEngine,
                CombatBackendKind.BossModReborn,
                interaction.Behavior);

    private bool TryActivateBossModCombat(FateInteractionState interaction, IFate? liveFate, bool preferNpcInteraction)
    {
        if (!this.TryBeginBackendActivation(
            interaction,
            engineName: "BossMod Reborn",
            hasLiveFate: liveFate is not null,
            selectedForEncounter: this.ShouldUseBossModCombatEngine(interaction),
            backendAlreadyActive: interaction.BossModCombatActive,
            anotherBackendActive: interaction.WrathComboCombatActive || interaction.RotationSolverCombatActive || interaction.NativeCombatActive,
            lastAttemptUtc: interaction.LastBossModHandoffAttemptUtc,
            retrySeconds: BossModCombatRetrySeconds,
            preferNpcInteraction: preferNpcInteraction,
            recordAttemptUtc: now => interaction.LastBossModHandoffAttemptUtc = now,
            logStatus: this.LogBossModStatus,
            backendNotSelectedMessage: $"BossMod Reborn is not selected for {interaction.FateName}; skipping BossMod activation."))
        {
            return false;
        }
        return this.TryStartBackendActivation(
            isBackendAvailable: this.bossModIpc.IsAvailable,
            logStatus: (message, warn) => this.LogBossModStatus(interaction, message, warn),
            unavailableMessage: "BossMod Reborn is not available; combat handoff is waiting.",
            activateBackend: () => this.TryStartBossModCombatSession(interaction, liveFate),
            activationFailureMessage: $"BossMod Reborn handoff failed for {interaction.FateName}; combat handoff is waiting.");
    }

    private bool TryStartBossModCombatSession(FateInteractionState interaction, IFate? liveFate)
    {
        var desiredPreset = this.GetConfiguredBossModPresetName();
        var desiredAiPreset = this.configuration.BossModAiPresetName?.Trim() ?? string.Empty;
        var startResult = this.bossModCombatStart.TryStart(interaction.FateName, desiredPreset, desiredAiPreset);
        interaction.BossModOriginalPresetKnown = startResult.OriginalPresetKnown;
        interaction.BossModOriginalPresetName = startResult.OriginalPresetName;
        interaction.BossModOriginalAiPresetKnown = startResult.OriginalAiPresetKnown;
        interaction.BossModOriginalAiPresetName = startResult.OriginalAiPresetName;
        if (!startResult.Started)
        {
            var nativeProfile = this.GetCurrentNativeCombatProfile();
            var statuses = this.combatBackendCompatibility.GetBackendStatuses(nativeProfile is not null, nativeProfile?.Label);
            var bossStatus = statuses.FirstOrDefault(status => status.Kind == CombatBackendKind.BossModReborn);
            var detail = bossStatus is null
                ? startResult.FailureMessage
                : $"{startResult.FailureMessage} Compatibility snapshot: available={bossStatus.Available}, summary={bossStatus.Summary}.";
            this.LogBossModStatus(interaction, detail, warning: true);
            this.AppendCombatBackendTelemetry(interaction, "BossMod", "Start", success: false, detail: detail);
            return false;
        }

        interaction.BossModDesiredPresetName = startResult.DesiredPresetName;
        interaction.BossModDesiredAiPresetName = startResult.DesiredAiPresetName;
        this.ApplyBackendStartState(
            interaction,
            movementContext: "MainWindow.BossMod (Activate)",
            hasLiveFate: liveFate is not null,
            applyState: startTimes =>
            {
                interaction.BossModCombatActive = true;
                interaction.BossModActivatedUtc = startTimes.ActivatedUtc;
                interaction.LastBossModLiveFateUtc = startTimes.LastLiveFateUtc;
                interaction.LastBossModStatusUtc = DateTime.MinValue;
            });

        this.PublishBackendActivationStatus(
            startResult.RouteStatusMessage,
            "BossMod Reborn handoff armed for {FateName}; preset={Preset}, aiPreset={AiPreset}",
            interaction.FateName,
            startResult.DesiredPresetName,
            string.IsNullOrWhiteSpace(startResult.DesiredAiPresetName) ? "<none>" : startResult.DesiredAiPresetName);
        this.AppendCombatBackendTelemetry(interaction, "BossMod", "Start", success: true);
        return true;
    }

    private void ProcessBossModCombatSession(FateInteractionState interaction, IFate? liveFate)
    {
        if (!interaction.BossModCombatActive)
        {
            return;
        }

        if (!this.combatBackendPolicy.ShouldMaintainBackend(
            this.configuration.CombatEngine,
            CombatBackendKind.BossModReborn,
            interaction.SuppressBossModForCurrentEncounter))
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

    internal void StopBossModCombatSession(FateInteractionState interaction, string? statusMessage, bool clearInteraction)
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
        var activatedUtc = interaction.BossModActivatedUtc;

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
        this.AppendCombatBackendStopTelemetry(interaction, "BossMod", activatedUtc, clearInteraction, statusMessage);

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
        if (!this.TryLogCombatStatus(interaction.LastBossModStatusUtc, 5d, message, warning))
        {
            return;
        }

        interaction.LastBossModStatusUtc = DateTime.UtcNow;
    }

}
