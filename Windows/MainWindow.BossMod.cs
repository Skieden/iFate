using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using iFate;
using iFate.Services.Combat;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const double BossModCombatRetrySeconds = 2d;
    private const double BossModCombatReleaseDelaySeconds = 10d;
    private const double BossModMissingModuleFallbackSeconds = 8d;

    private bool bossModCustomPresetMode;
    private bool bossModCustomRotationPresetMode;
    private string bossModPresetEdit = "";
    private string bossModRotationPresetEdit = "";
    private DateTime bossModPresetListAfter;
    private IReadOnlyList<string> bossModPresetNames = [];

    private void DrawBossModPresetSelector(bool rotation)
    {
        var configured = (rotation ? this.configuration.BossModRotationPresetName : this.configuration.BossModCombatPresetName) ?? "";
        var label = rotation ? "BossMod rotation preset" : "BossMod combat preset";
        var supported = rotation ? this.bossModIpc.SupportsRotationPresetControl() : this.bossModIpc.SupportsPresetControl();
        if (!rotation && DateTime.UtcNow >= this.bossModPresetListAfter)
        { this.bossModPresetListAfter = DateTime.UtcNow.AddSeconds(5); this.bossModPresetNames = this.bossModIpc.GetPresetNames(); }
        void Save(string value)
        {
            if (rotation) this.configuration.BossModRotationPresetName = value;
            else this.configuration.BossModCombatPresetName = value;
            this.configuration.Save();
        }
        ImGui.PushID(rotation ? "bossRotationSelector" : "bossPresetSelector");
        try
        {
            if (ImGui.BeginCombo(label, configured.Length == 0 ? "Keep current preset" : configured))
            {
                if (ImGui.Selectable("Keep current preset", configured.Length == 0))
                { Save(""); if (rotation) this.bossModCustomRotationPresetMode = false; else this.bossModCustomPresetMode = false; }
                var names = rotation ? Array.Empty<string>() : this.bossModPresetNames;
                foreach (var name in names)
                    if (ImGui.Selectable(name, configured == name))
                    { Save(name); this.bossModCustomPresetMode = false; }
                if (ImGui.Selectable("Custom preset name..."))
                {
                    if (rotation) { this.bossModCustomRotationPresetMode = true; this.bossModRotationPresetEdit = configured; }
                    else { this.bossModCustomPresetMode = true; this.bossModPresetEdit = configured; }
                }
                ImGui.EndCombo();
            }
            if (rotation ? this.bossModCustomRotationPresetMode : this.bossModCustomPresetMode)
            {
                if (rotation) ImGui.InputText("Name", ref this.bossModRotationPresetEdit, 100);
                else ImGui.InputText("Name", ref this.bossModPresetEdit, 100);
                if (ImGui.Button("Save preset name"))
                { Save((rotation ? this.bossModRotationPresetEdit : this.bossModPresetEdit).Trim()); if(rotation) this.bossModCustomRotationPresetMode = false; else this.bossModCustomPresetMode = false; }
                ImGui.SameLine(); if (ImGui.Button("Cancel")) { if(rotation) this.bossModCustomRotationPresetMode = false; else this.bossModCustomPresetMode = false; }
            }
            if (!supported) ImGui.TextWrapped("This BossMod preset-control API is not currently available. Saved names apply when a compatible integration is loaded.");
            if (!rotation && this.bossModPresetNames.Count == 0) ImGui.TextWrapped("Preset list unavailable. Enter an exact custom name or keep the current preset.");
            ImGui.TextWrapped("Selection is saved for the next combat handoff; it does not start combat.");
        }
        finally { ImGui.PopID(); }
    }

    private string BuildBossModCombatEngineSummary()
    {
        var presetName = this.GetConfiguredBossModPresetName();
        var presetSummary = string.IsNullOrWhiteSpace(presetName) ? "BossMod handoff on" : $"BossMod handoff on ({presetName})";
        if (string.IsNullOrWhiteSpace(this.configuration.BossModRotationPresetName))
        {
            return presetSummary + ".";
        }

        return $"{presetSummary}, rotation preset {this.configuration.BossModRotationPresetName.Trim()}.";
    }

    private void DrawBossModEngineSettings()
    {
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "BossMod");

        var available = this.bossModIpc.IsAvailable();
        ImGui.TextColored(
            available ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.42f, 0.42f, 1f),
            available
                ? "BossMod IPC is available for combat handoff."
                : "BossMod was not detected; combat handoff will stay manual until it is loaded.");

        this.DrawBossModPresetSelector(rotation: false);
        this.DrawBossModPresetSelector(rotation: true);
        this.DrawBundledBossModPreset();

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

            if (this.bossModIpc.TryGetRotationPreset(out var activeRotationPreset) && !string.IsNullOrWhiteSpace(activeRotationPreset))
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Current BossMod rotation preset: {activeRotationPreset}");
            }
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "iFate still owns routing, landing, prompt handling, level sync, and nearby event interaction. BossMod only takes over once the arrival flow is clear enough for combat.");
    }

    private string GetConfiguredBossModPresetName()
        => this.configuration.BossModCombatPresetName?.Trim() ?? string.Empty;

    private bool ShouldUseBossModCombatEngine(FateInteractionState interaction)
        => !interaction.SuppressBossModForCurrentEncounter
            && (interaction.BossModCollectionFallback || this.combatBackendPolicy.ShouldUseBackend(
                this.EffectiveCombatEngine(interaction),
                CombatBackendKind.BossModReborn,
                interaction.PriorityForlornId != 0 ? FateBehaviorType.GenericCombat : interaction.Behavior));

    private bool TryActivateBossModCombat(FateInteractionState interaction, IFate? liveFate, bool preferNpcInteraction)
    {
        if (!this.TryBeginBackendActivation(
            interaction,
            engineName: "BossMod",
            hasLiveFate: liveFate is not null,
            selectedForEncounter: this.ShouldUseBossModCombatEngine(interaction),
            backendAlreadyActive: interaction.BossModCombatActive,
            anotherBackendActive: interaction.WrathComboCombatActive || interaction.RotationSolverCombatActive || interaction.NativeCombatActive,
            lastAttemptUtc: interaction.LastBossModHandoffAttemptUtc,
            retrySeconds: BossModCombatRetrySeconds,
            preferNpcInteraction: preferNpcInteraction,
            recordAttemptUtc: now => interaction.LastBossModHandoffAttemptUtc = now,
            logStatus: this.LogBossModStatus,
            backendNotSelectedMessage: $"BossMod is not selected for {interaction.FateName}; skipping BossMod activation."))
        {
            return false;
        }
        return this.TryStartBackendActivation(
            isBackendAvailable: this.bossModIpc.IsAvailable,
            logStatus: (message, warn) => this.LogBossModStatus(interaction, message, warn),
            unavailableMessage: "BossMod is not available; combat handoff is waiting.",
            activateBackend: () => this.TryStartBossModCombatSession(interaction, liveFate),
            activationFailureMessage: $"BossMod handoff failed for {interaction.FateName}; combat handoff is waiting.");
    }

    private bool TryStartBossModCombatSession(FateInteractionState interaction, IFate? liveFate)
    {
        var desiredPreset = this.GetConfiguredBossModPresetName();
        var desiredRotationPreset = this.bossModIpc.SupportsRotationPresetControl() ? this.configuration.BossModRotationPresetName?.Trim() ?? string.Empty : string.Empty;
        var presets = this.bossModIpc.GetPresetNames();
        // Questionable's preset is tuned for quest battles; FATEs use iFate's own preset when BossMod can install it.
        if (desiredPreset.Length == 0 || string.Equals(desiredPreset, "Questionable", StringComparison.Ordinal))
        {
            var bundled = this.EnsureIFateBossModPreset();
            if (bundled.Length > 0)
            {
                desiredPreset = bundled;
                presets = this.bossModIpc.GetPresetNames();
                if (this.configuration.BossModCombatPresetName != bundled) { this.configuration.BossModCombatPresetName = bundled; this.configuration.Save(); }
            }
        }
        if (desiredPreset.Length == 0)
        {
            if (this.bossModIpc.TryGetActivePreset(out var current) && !string.IsNullOrWhiteSpace(current)) desiredPreset = current;
            else desiredPreset = presets.FirstOrDefault(p => p == "Questionable") ?? "";
            if (desiredPreset.Length == 0)
            {
                this.LogBossModStatus(interaction, "Choose an available BossMod combat preset before starting the handoff.", true);
                return false;
            }
        }
        else if (presets.Count > 0 && !presets.Contains(desiredPreset, StringComparer.Ordinal))
        {
            this.LogBossModStatus(interaction, $"Saved BossMod preset '{desiredPreset}' is unavailable. Choose an installed preset.", true);
            return false;
        }
        desiredPreset = this.PrepareBossModSessionPreset(interaction, desiredPreset);
        if (interaction.BossModCollectionFallback && interaction.BossModOwnedPreset.Length == 0) return false;
        var rsrKnown = this.rotationSolverIpc.TryGetAutorotationActive(out var rsrActive);
        if (this.rotationSolverIpc.IsAvailable() && (!rsrKnown || rsrActive) && (!this.rotationSolverIpc.TrySetOffMode()
            || this.rotationSolverIpc.TryGetAutorotationActive(out var rsrStillActive) && rsrStillActive))
        { this.DeleteBossModSessionPreset(interaction); this.LogBossModStatus(interaction, "RSR did not release Auto mode; BossMod activation blocked to prevent competing rotations.", true); return false; }
        var startResult = this.bossModCombatStart.TryStart(interaction.FateName, desiredPreset, desiredRotationPreset);
        interaction.BossModOriginalPresetKnown = startResult.OriginalPresetKnown;
        interaction.BossModOriginalPresetName = startResult.OriginalPresetName;
        interaction.BossModOriginalRotationPresetKnown = startResult.OriginalRotationPresetKnown;
        interaction.BossModOriginalRotationPresetName = startResult.OriginalRotationPresetName;
        if (!startResult.Started)
        {
            this.DeleteBossModSessionPreset(interaction);
            var nativeProfile = this.GetCurrentNativeCombatProfile();
            var statuses = this.combatBackendCompatibility.GetBackendStatuses(nativeProfile is not null, nativeProfile?.Label);
            var bossStatus = statuses.FirstOrDefault(status => status.Kind == CombatBackendKind.BossModReborn);
            var detail = bossStatus is null
                ? startResult.FailureMessage
                : $"{startResult.FailureMessage} Compatibility snapshot: available={bossStatus.Available}, summary={bossStatus.Summary}.";
            this.LogBossModStatus(interaction, detail, warning: true);
            return false;
        }

        interaction.BossModDesiredPresetName = startResult.DesiredPresetName;
        interaction.BossModDesiredRotationPresetName = startResult.DesiredRotationPresetName;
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
            "BossMod handoff armed for {FateName}; preset={Preset}, RotationPreset={RotationPreset}",
            interaction.FateName,
            startResult.DesiredPresetName,
            string.IsNullOrWhiteSpace(startResult.DesiredRotationPresetName) ? "<none>" : startResult.DesiredRotationPresetName);
        return true;
    }

    private void ProcessBossModCombatSession(FateInteractionState interaction, IFate? liveFate)
    {
        if (!interaction.BossModCombatActive)
        {
            return;
        }

        if (interaction.BossModCollectionFallback && (!this.configuration.FarmingRun.CollectItemsAndHandIn
            || !this.configuration.FarmingRun.CollectionBossModFallback))
        {
            this.StopBossModCombatSession(interaction, "Collection fallback disabled; BossMod handoff released.", clearInteraction: false);
            return;
        }

        if (!interaction.BossModCollectionFallback && !this.combatBackendPolicy.ShouldMaintainBackend(
            this.EffectiveCombatEngine(interaction),
            CombatBackendKind.BossModReborn,
            interaction.SuppressBossModForCurrentEncounter))
        {
            this.StopBossModCombatSession(interaction, "BossMod combat handoff released.", clearInteraction: false);
            return;
        }

        if (!this.bossModIpc.IsAvailable())
        {
            if (this.RecoverCombatProvider(interaction, RecoverableCombatProvider.BossMod, "BossMod became unavailable.")) return;
            this.StopBossModCombatSession(interaction, "BossMod became unavailable; combat handoff released.", clearInteraction: false);
            return;
        }

        if (this.configuration.AutoAcceptFateDialogs && liveFate is not null)
        {
            var localPlayer = this.objectTable.LocalPlayer;
            if (localPlayer is not null)
            {
                _ = this.TryHandleFateSelectStringPrompt(localPlayer.Position)
                    || this.TryHandleFateYesNoPrompt(localPlayer.Position)
                    || this.TryHandleFateSelectIconStringPrompt(localPlayer.Position)
                    || this.TryHandleFateTalkPrompt(localPlayer.Position);
            }
        }

        if (liveFate is not null)
        {
            interaction.LastBossModLiveFateUtc = DateTime.UtcNow;

            var rotationKnown = this.bossModIpc.TryIsAutorotationActive(out var rotationActive);
            // Module queries are only a fallback when the public rotation-state channel is unavailable.
            var hasActiveModule = !rotationKnown && (this.bossModIpc.TryHasActiveModule(out var activeModule) ? activeModule
                : this.bossModIpc.TryGetActiveModuleName(out var activeModuleName) && !string.IsNullOrWhiteSpace(activeModuleName));
            if ((rotationKnown ? !rotationActive : !hasActiveModule && !this.condition[ConditionFlag.InCombat])
                && interaction.BossModActivatedUtc != DateTime.MinValue
                && (DateTime.UtcNow - interaction.BossModActivatedUtc).TotalSeconds >= BossModMissingModuleFallbackSeconds)
            {
                if (!interaction.BossModCollectionFallback && this.RecoverCombatProvider(interaction, RecoverableCombatProvider.BossMod,
                    "BossMod has no active rotation for the current job.")) return;
                interaction.SuppressBossModForCurrentEncounter = true;
                this.pluginLog?.Warning(
                    "BossMod has no active job rotation for {FateName}; trying another full rotation provider.",
                    interaction.FateName);
                this.StopBossModCombatSession(interaction, statusMessage: null, clearInteraction: false);

                if (this.TryActivateConfiguredCombatEngine(interaction, liveFate, preferNpcInteraction: false))
                {
                    return;
                }

                var fallbackFailureMessage = $"BossMod has no active job rotation for {interaction.FateName}, and no alternate full rotation is ready.";
                this.SetRouteActionStatus(fallbackFailureMessage, new Vector4(0.92f, 0.42f, 0.42f, 1f));
                this.pluginLog?.Warning(fallbackFailureMessage);
                return;
            }

            if (!interaction.BossModCollectionFallback)
            {
                this.UpdateBossModDamageStrategies(interaction);
                this.ProcessBossModOwnedMobility(interaction, liveFate);
            }
            this.UpdateViperDashStrategy(interaction);
            this.TryGenerateFateObstacleMap(interaction, liveFate);
        }
        else if (!this.condition[ConditionFlag.InCombat]
            && !this.IsAnyFateDialogOpen()
            && interaction.LastBossModLiveFateUtc != DateTime.MinValue
            && (DateTime.UtcNow - interaction.LastBossModLiveFateUtc).TotalSeconds >= BossModCombatReleaseDelaySeconds)
        {
            this.StopBossModCombatSession(interaction, $"BossMod handoff cleared for {interaction.FateName}; the FATE is no longer active.", clearInteraction: true);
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

        this.ResumeBossModMovement(interaction);
        this.ReleaseFarmingStrategies();
        this.ReleaseBossModDamageStrategies();
        this.ReleaseViperDashStrategy();
        this.ReleaseFateObstacleMap();

        if (interaction.BossModOriginalPresetKnown
            && this.bossModIpc.TryGetActivePreset(out var activePreset) && activePreset == interaction.BossModDesiredPresetName)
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

        if (interaction.BossModOriginalRotationPresetKnown && interaction.BossModDesiredRotationPresetName.Length > 0
            && this.bossModIpc.TryGetRotationPreset(out var activeRotationPreset) && activeRotationPreset == interaction.BossModDesiredRotationPresetName)
        {
            if (string.IsNullOrWhiteSpace(interaction.BossModOriginalRotationPresetName))
            {
                _ = this.bossModIpc.TryClearRotationPreset();
            }
            else
            {
                _ = this.bossModIpc.TrySetRotationPreset(interaction.BossModOriginalRotationPresetName);
            }
        }

        interaction.BossModCombatActive = false;
        interaction.BossModCollectionFallback = false;
        this.DeleteBossModSessionPreset(interaction);
        interaction.BossModDesiredPresetName = string.Empty;
        interaction.BossModDesiredRotationPresetName = string.Empty;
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
        var activeRotationPreset = this.bossModIpc.TryGetRotationPreset(out var RotationPreset) ? RotationPreset : interaction.BossModDesiredRotationPresetName;
        var moduleName = this.bossModIpc.TryGetActiveModuleName(out var activeModuleName) ? activeModuleName : string.Empty;
        var hasActiveModule = this.bossModIpc.TryHasActiveModule(out var activeModule) ? activeModule : !string.IsNullOrWhiteSpace(moduleName);

        var detail = string.IsNullOrWhiteSpace(activePreset)
            ? $"BossMod is taking point for {interaction.FateName}."
            : $"BossMod is taking point for {interaction.FateName} with preset {activePreset}.";

        if (!string.IsNullOrWhiteSpace(activeRotationPreset))
        {
            detail += $" rotation preset: {activeRotationPreset}.";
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
