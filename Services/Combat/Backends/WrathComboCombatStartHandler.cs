using iFate.Services.Combat;

namespace iFate.Services.Combat.Backends;

internal sealed class WrathComboCombatStartHandler
{
    private static readonly string[] OptionalBoolOptions =
    [
        "BypassQuest",
        "QuestPriority",
        "ManageKardia",
        "AutoRez",
        "AutoRezDPSJobs",
        "AutoCleanse",
        "OrbwalkerIntegration",
        "AutoRezOutOfParty",
        "AutoRezDPSJobsHealersOnly",
        "DPSAlwaysHardTarget",
        "HealerAlwaysHardTarget",
    ];

    private readonly Func<(bool Granted, Guid Lease)> registerForLease;
    private readonly Func<Guid, string, bool, bool> setConfigBool;
    private readonly Func<Guid, bool, bool> setAutoRotationState;
    private readonly Func<(bool Known, bool Enabled)> getAutoRotationState;
    private readonly Func<Guid, bool> setCurrentJobReady;
    private readonly Func<Guid, bool> releaseControl;

    public WrathComboCombatStartHandler(WrathComboIpcClient wrathComboIpc)
        : this(
            registerForLease: () =>
            {
                var granted = wrathComboIpc.TryRegisterForLease(out var lease);
                return (granted, lease);
            },
            setConfigBool: wrathComboIpc.TrySetConfigBool,
            setAutoRotationState: wrathComboIpc.TrySetAutoRotationState,
            getAutoRotationState: () =>
            {
                var known = wrathComboIpc.TryGetAutoRotationState(out var enabled);
                return (known, enabled);
            },
            setCurrentJobReady: wrathComboIpc.TrySetCurrentJobAutoRotationReady,
            releaseControl: wrathComboIpc.TryReleaseControl)
    {
    }

    internal WrathComboCombatStartHandler(
        Func<(bool Granted, Guid Lease)> registerForLease,
        Func<Guid, string, bool, bool> setConfigBool,
        Func<Guid, bool, bool> setAutoRotationState,
        Func<(bool Known, bool Enabled)> getAutoRotationState,
        Func<Guid, bool> setCurrentJobReady,
        Func<Guid, bool> releaseControl)
    {
        this.registerForLease = registerForLease;
        this.setConfigBool = setConfigBool;
        this.setAutoRotationState = setAutoRotationState;
        this.getAutoRotationState = getAutoRotationState;
        this.setCurrentJobReady = setCurrentJobReady;
        this.releaseControl = releaseControl;
    }

    public WrathComboCombatStartResult TryStart(bool includeNpcs, bool onlyAttackInCombat)
    {
        var (granted, lease) = this.registerForLease();
        if (!granted)
        {
            return new WrathComboCombatStartResult(
                Started: false,
                Lease: null,
                FailureMessage: "Wrath Combo did not grant a control lease yet; combat handoff is waiting.",
                ProfileReady: false,
                AutoRotationReady: false,
                CurrentJobReady: false);
        }

        // Wrath API option names and availability can vary by release; optional baseline settings stay best effort,
        // but the required handoff flags must apply before iFate keeps the lease.
        var requiredConfigReady = true;
        requiredConfigReady &= this.setConfigBool(lease, "FATEPriority", true);
        requiredConfigReady &= this.setConfigBool(lease, "BypassFATE", false);
        requiredConfigReady &= this.setConfigBool(lease, "IncludeNPCs", includeNpcs);
        requiredConfigReady &= this.setConfigBool(lease, "OnlyAttackInCombat", onlyAttackInCombat);
        this.ApplyOptionalBaseline(lease);
        var autoRotationReady = this.setAutoRotationState(lease, true);
        if (!autoRotationReady)
        {
            var (known, enabled) = this.getAutoRotationState();
            if (known && enabled)
            {
                autoRotationReady = true;
            }
        }
        var currentJobReady = this.setCurrentJobReady(lease);
        if (!requiredConfigReady)
        {
            _ = this.releaseControl(lease);
            return new WrathComboCombatStartResult(
                Started: false,
                Lease: null,
                FailureMessage: "Wrath Combo required combat handoff configuration could not be applied.",
                ProfileReady: false,
                AutoRotationReady: autoRotationReady,
                CurrentJobReady: currentJobReady);
        }

        if (!autoRotationReady)
        {
            _ = this.releaseControl(lease);
            return new WrathComboCombatStartResult(
                Started: false,
                Lease: null,
                FailureMessage: string.Empty,
                ProfileReady: true,
                AutoRotationReady: autoRotationReady,
                CurrentJobReady: currentJobReady);
        }

        if (!currentJobReady)
        {
            _ = this.releaseControl(lease);
            return new WrathComboCombatStartResult(false,null,"Wrath Combo current-job rotation is not ready; handoff deferred.",true,autoRotationReady,false);
        }

        return new WrathComboCombatStartResult(
            Started: true,
            Lease: lease,
            FailureMessage: string.Empty,
            ProfileReady: true,
            AutoRotationReady: autoRotationReady,
            CurrentJobReady: currentJobReady);
    }

    private void ApplyOptionalBaseline(Guid lease)
    {
        foreach (var optionName in OptionalBoolOptions)
        {
            var value = optionName switch
            {
                "ManageKardia" => true,
                "AutoRez" => true,
                "AutoRezDPSJobs" => true,
                "AutoCleanse" => true,
                _ => false,
            };

            _ = this.setConfigBool(lease, optionName, value);
        }
    }
}

internal sealed record WrathComboCombatStartResult(
    bool Started,
    Guid? Lease,
    string FailureMessage,
    bool ProfileReady,
    bool AutoRotationReady,
    bool CurrentJobReady);
