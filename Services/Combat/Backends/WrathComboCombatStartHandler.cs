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
            setCurrentJobReady: wrathComboIpc.TrySetCurrentJobAutoRotationReady,
            releaseControl: wrathComboIpc.TryReleaseControl)
    {
    }

    internal WrathComboCombatStartHandler(
        Func<(bool Granted, Guid Lease)> registerForLease,
        Func<Guid, string, bool, bool> setConfigBool,
        Func<Guid, bool, bool> setAutoRotationState,
        Func<Guid, bool> setCurrentJobReady,
        Func<Guid, bool> releaseControl)
    {
        this.registerForLease = registerForLease;
        this.setConfigBool = setConfigBool;
        this.setAutoRotationState = setAutoRotationState;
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

        var profileReady = this.setConfigBool(lease, "FATEPriority", true)
            && this.setConfigBool(lease, "BypassFATE", false)
            && this.setConfigBool(lease, "IncludeNPCs", includeNpcs)
            && this.setConfigBool(lease, "OnlyAttackInCombat", onlyAttackInCombat);
        this.ApplyOptionalBaseline(lease);
        var autoRotationReady = this.setAutoRotationState(lease, true);
        var currentJobReady = this.setCurrentJobReady(lease);
        if (!profileReady || !autoRotationReady || !currentJobReady)
        {
            _ = this.releaseControl(lease);
            return new WrathComboCombatStartResult(
                Started: false,
                Lease: null,
                FailureMessage: string.Empty,
                ProfileReady: profileReady,
                AutoRotationReady: autoRotationReady,
                CurrentJobReady: currentJobReady);
        }

        return new WrathComboCombatStartResult(
            Started: true,
            Lease: lease,
            FailureMessage: string.Empty,
            ProfileReady: profileReady,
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
