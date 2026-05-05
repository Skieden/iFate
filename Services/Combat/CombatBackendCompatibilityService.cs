namespace iFate.Services.Combat;

internal sealed class CombatBackendCompatibilityService
{
    private static readonly string[] InstallationLookupNames =
    [
        "BossModReborn",
        "BossMod",
        "RotationSolver",
        "WrathCombo",
    ];

    private readonly InstalledPluginManifestResolver manifestResolver;
    private readonly BossModIpcClient bossModIpc;
    private readonly WrathComboIpcClient wrathComboIpc;
    private readonly RotationSolverIpcClient rotationSolverIpc;
    private bool manifestCacheInitialized;
    private DateTime lastManifestRefreshUtc = DateTime.MinValue;
    private IReadOnlyList<CombatBackendInstallation> cachedInstallations = Array.Empty<CombatBackendInstallation>();

    public CombatBackendCompatibilityService(
        BossModIpcClient bossModIpc,
        WrathComboIpcClient wrathComboIpc,
        RotationSolverIpcClient rotationSolverIpc,
        string? installedPluginsRoot = null)
    {
        this.manifestResolver = new InstalledPluginManifestResolver(installedPluginsRoot);
        this.bossModIpc = bossModIpc;
        this.wrathComboIpc = wrathComboIpc;
        this.rotationSolverIpc = rotationSolverIpc;
    }

    public IReadOnlyList<CombatBackendStatus> GetBackendStatuses(bool nativeAvailable, string? nativeProfileLabel)
    {
        var installations = this.GetInstallations();

        var bossModRebornInstallation = PickLatestInstallation(installations, "BossModReborn");
        var legacyBossModInstallation = PickLatestInstallation(installations, "BossMod");
        var bossModInstallation = bossModRebornInstallation ?? legacyBossModInstallation;
        var bossModCapabilities = CombatBackendCapability.None;
        if (this.bossModIpc.SupportsPresetControl())
        {
            bossModCapabilities |= CombatBackendCapability.PresetSelection;
        }

        if (this.bossModIpc.SupportsAiPresetControl())
        {
            bossModCapabilities |= CombatBackendCapability.AiPresetSelection;
        }

        if (this.bossModIpc.SupportsActiveModuleQueries())
        {
            bossModCapabilities |= CombatBackendCapability.ActiveModuleQuery;
        }

        var bossModAvailable = this.bossModIpc.IsAvailable();
        var bossModNotes = new List<string>();
        if (bossModRebornInstallation is not null && legacyBossModInstallation is not null)
        {
            bossModNotes.Add($"Legacy BossMod {legacyBossModInstallation.EffectiveVersion} is also installed.");
        }
        else if (bossModRebornInstallation is null && legacyBossModInstallation is not null)
        {
            bossModNotes.Add($"Only legacy BossMod {legacyBossModInstallation.EffectiveVersion} was detected.");
        }

        if (!bossModAvailable && bossModInstallation is not null)
        {
            bossModNotes.Add("Preset or module IPC channels were not ready during the latest probe.");
        }

        var wrathInstallation = PickLatestInstallation(installations, "WrathCombo");
        var wrathCapabilities = CombatBackendCapability.None;
        if (this.wrathComboIpc.SupportsLeaseControl())
        {
            wrathCapabilities |= CombatBackendCapability.LeaseControl;
        }

        if (this.wrathComboIpc.SupportsAutoRotationStateControl())
        {
            wrathCapabilities |= CombatBackendCapability.AutoRotationControl;
        }

        if (this.wrathComboIpc.SupportsJobReadinessControl())
        {
            wrathCapabilities |= CombatBackendCapability.JobReadiness;
        }

        var wrathAvailable = this.wrathComboIpc.IsAvailable();
        var wrathJobReadyKnown = this.wrathComboIpc.TryIsCurrentJobAutoRotationReady(out var wrathJobReady);
        var wrathNotes = new List<string>();
        if (!wrathAvailable && wrathInstallation is not null)
        {
            wrathNotes.Add("Lease or autorotation IPC channels were not ready during the latest probe.");
        }
        else if (wrathAvailable && wrathJobReadyKnown && !wrathJobReady)
        {
            wrathNotes.Add("The installed plugin reported that the current job is not ready for autorotation.");
        }

        var rotationInstallation = PickLatestInstallation(installations, "RotationSolver");
        var rotationCapabilities = CombatBackendCapability.None;
        if (this.rotationSolverIpc.SupportsModeSwitching())
        {
            rotationCapabilities |= CombatBackendCapability.ModeSwitching;
        }

        var rotationAvailable = this.rotationSolverIpc.IsAvailable();
        var rotationNotes = new List<string>();
        if (rotationAvailable && !this.rotationSolverIpc.SupportsModeSwitching())
        {
            rotationNotes.Add("Availability fell back to a probe channel; operating-mode control was not confirmed.");
        }
        else if (!rotationAvailable && rotationInstallation is not null)
        {
            rotationNotes.Add("Rotation Solver is installed, but its IPC channels were not ready during the latest probe.");
        }

        var nativeCapabilities = CombatBackendCapability.NativeRotation
            | CombatBackendCapability.SharedMobility
            | CombatBackendCapability.HazardAvoidance
            | CombatBackendCapability.SurvivalActions;
        var nativeNotes = new List<string>();
        if (!nativeAvailable)
        {
            nativeNotes.Add("No internal action profile is available for the current job.");
        }

        return
        [
            new CombatBackendStatus(
                CombatBackendKind.BossModReborn,
                "BossMod Reborn",
                bossModAvailable,
                bossModCapabilities,
                bossModInstallation,
                BuildExternalSummary(bossModAvailable, bossModInstallation),
                bossModNotes),
            new CombatBackendStatus(
                CombatBackendKind.WrathCombo,
                "Wrath Combo",
                wrathAvailable,
                wrathCapabilities,
                wrathInstallation,
                wrathAvailable
                    ? wrathJobReadyKnown
                        ? wrathJobReady ? "IPC ready; current job ready" : "IPC ready; current job not ready"
                        : "IPC ready"
                    : BuildExternalSummary(false, wrathInstallation),
                wrathNotes),
            new CombatBackendStatus(
                CombatBackendKind.RotationSolverReborn,
                "Rotation Solver Reborn",
                rotationAvailable,
                rotationCapabilities,
                rotationInstallation,
                rotationAvailable
                    ? this.rotationSolverIpc.SupportsModeSwitching() ? "IPC ready; mode switching available" : "IPC partially ready"
                    : BuildExternalSummary(false, rotationInstallation),
                rotationNotes),
            new CombatBackendStatus(
                CombatBackendKind.InternalTactical,
                "iFate Internal",
                nativeAvailable,
                nativeCapabilities,
                null,
                nativeAvailable
                    ? $"profile {nativeProfileLabel?.Trim() ?? "available"}"
                    : "no internal profile for the current job",
                nativeNotes),
        ];
    }

    public static string FormatCapabilities(CombatBackendCapability capabilities)
    {
        if (capabilities == CombatBackendCapability.None)
        {
            return string.Empty;
        }

        var labels = new List<string>(8);
        AppendCapabilityLabel(labels, capabilities, CombatBackendCapability.PresetSelection, "preset selection");
        AppendCapabilityLabel(labels, capabilities, CombatBackendCapability.AiPresetSelection, "AI preset selection");
        AppendCapabilityLabel(labels, capabilities, CombatBackendCapability.ActiveModuleQuery, "module query");
        AppendCapabilityLabel(labels, capabilities, CombatBackendCapability.LeaseControl, "lease control");
        AppendCapabilityLabel(labels, capabilities, CombatBackendCapability.AutoRotationControl, "autorotation control");
        AppendCapabilityLabel(labels, capabilities, CombatBackendCapability.JobReadiness, "job readiness");
        AppendCapabilityLabel(labels, capabilities, CombatBackendCapability.ModeSwitching, "mode switching");
        AppendCapabilityLabel(labels, capabilities, CombatBackendCapability.NativeRotation, "native rotation");
        AppendCapabilityLabel(labels, capabilities, CombatBackendCapability.SharedMobility, "shared mobility");
        AppendCapabilityLabel(labels, capabilities, CombatBackendCapability.HazardAvoidance, "hazard avoidance");
        AppendCapabilityLabel(labels, capabilities, CombatBackendCapability.SurvivalActions, "survival actions");
        return string.Join(", ", labels);
    }

    private IReadOnlyList<CombatBackendInstallation> GetInstallations()
    {
        if (this.manifestCacheInitialized && (DateTime.UtcNow - this.lastManifestRefreshUtc).TotalSeconds < 15d)
        {
            return this.cachedInstallations;
        }

        this.cachedInstallations = this.manifestResolver.ResolveAll(InstallationLookupNames);
        this.lastManifestRefreshUtc = DateTime.UtcNow;
        this.manifestCacheInitialized = true;
        return this.cachedInstallations;
    }

    private static CombatBackendInstallation? PickLatestInstallation(IReadOnlyList<CombatBackendInstallation> installations, string internalName)
        => installations.FirstOrDefault(installation => string.Equals(installation.InternalName, internalName, StringComparison.OrdinalIgnoreCase));

    private static string BuildExternalSummary(bool available, CombatBackendInstallation? installation)
    {
        if (available)
        {
            return "IPC ready";
        }

        return installation is not null
            ? "installed but IPC not ready"
            : "not installed";
    }

    private static void AppendCapabilityLabel(List<string> labels, CombatBackendCapability capabilities, CombatBackendCapability flag, string label)
    {
        if ((capabilities & flag) != 0)
        {
            labels.Add(label);
        }
    }
}