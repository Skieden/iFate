using iFate;

namespace iFate.Services.Combat;

internal sealed class CombatCoordinatorService
{
    private readonly CombatSessionCoordinator sessionCoordinator;
    private readonly CombatConfiguredActivationPlannerService activationPlanner;
    private readonly AdaptiveCombatSelectionService adaptiveSelection;

    public CombatCoordinatorService(
        CombatSessionCoordinator sessionCoordinator,
        CombatConfiguredActivationPlannerService activationPlanner,
        AdaptiveCombatSelectionService adaptiveSelection)
    {
        this.sessionCoordinator = sessionCoordinator;
        this.activationPlanner = activationPlanner;
        this.adaptiveSelection = adaptiveSelection;
    }

    public bool HasAnyActiveBackend(CombatSessionSnapshot snapshot)
        => this.sessionCoordinator.HasAnyActiveBackend(snapshot);

    public CombatBackendKind? GetActiveBackend(CombatSessionSnapshot snapshot)
        => this.sessionCoordinator.GetActiveBackend(snapshot);

    public CombatActivationDirective PlanConfiguredActivation(
        CombatEngineKind configuredEngine,
        bool suppressBossModForCurrentEncounter,
        bool force,
        bool holdBossModActivation,
        bool holdRotationSolverActivation)
        => this.activationPlanner.Plan(
            configuredEngine,
            suppressBossModForCurrentEncounter,
            force,
            holdBossModActivation,
            holdRotationSolverActivation);

    public CombatConfiguredActivationPlan BuildConfiguredActivationExecutionPlan(
        CombatEngineKind configuredEngine,
        bool suppressBossModForCurrentEncounter,
        bool force,
        bool holdBossModActivation,
        bool holdRotationSolverActivation)
    {
        var directive = this.PlanConfiguredActivation(
            configuredEngine,
            suppressBossModForCurrentEncounter,
            force,
            holdBossModActivation,
            holdRotationSolverActivation);

        return directive.Kind switch
        {
            CombatActivationDirectiveKind.None => CombatConfiguredActivationPlan.None(configuredEngine),
            CombatActivationDirectiveKind.ActivateAdaptive => new(
                CombatConfiguredActivationExecutionKind.Adaptive,
                configuredEngine,
                LearningHoldEngineName: null,
                BackendSequence: Array.Empty<CombatBackendInvocationPlan>()),
            CombatActivationDirectiveKind.ActivateBackend => new(
                CombatConfiguredActivationExecutionKind.BackendSequence,
                configuredEngine,
                LearningHoldEngineName: null,
                BackendSequence:
                [
                    this.BuildBackendInvocationPlan(directive.Engine, allowOverride: force),
                ]),
            CombatActivationDirectiveKind.ActivateBossModFallback => new(
                CombatConfiguredActivationExecutionKind.BackendSequence,
                configuredEngine,
                LearningHoldEngineName: null,
                BackendSequence: this.BuildBossModFallbackSequence(holdRotationSolverActivation)),
            CombatActivationDirectiveKind.LearningHold => new(
                CombatConfiguredActivationExecutionKind.LearningHold,
                configuredEngine,
                this.GetEngineDisplayName(directive.Engine),
                BackendSequence: Array.Empty<CombatBackendInvocationPlan>()),
            _ => CombatConfiguredActivationPlan.None(configuredEngine),
        };
    }

    public IReadOnlyList<AdaptiveCombatCandidate> OrderAdaptiveCandidates(IEnumerable<AdaptiveCombatCandidate> candidates)
        => this.adaptiveSelection.OrderCandidates(candidates);

    public string GetEngineDisplayName(CombatEngineKind engine)
        => engine switch
        {
            CombatEngineKind.AdaptiveHybrid => "iFate Adaptive",
            CombatEngineKind.InternalTactical => "iFate Internal",
            CombatEngineKind.BossModReborn => "BossMod Reborn",
            CombatEngineKind.WrathCombo => "Wrath Combo",
            CombatEngineKind.RotationSolverReborn => "Rotation Solver Reborn",
            _ => "Manual",
        };

    public CombatSessionSnapshot BuildSessionSnapshot(
        bool bossModActive,
        bool wrathComboActive,
        bool rotationSolverActive,
        bool nativeCombatActive)
        => new(
            bossModActive,
            wrathComboActive,
            rotationSolverActive,
            nativeCombatActive);

    public void RouteActiveBackend(
        CombatSessionSnapshot snapshot,
        Action onRotationSolver,
        Action onWrathCombo,
        Action onBossMod,
        Action onInternal,
        Action? onNone = null)
    {
        switch (this.GetActiveBackend(snapshot))
        {
            case CombatBackendKind.RotationSolverReborn:
                onRotationSolver();
                return;
            case CombatBackendKind.WrathCombo:
                onWrathCombo();
                return;
            case CombatBackendKind.BossModReborn:
                onBossMod();
                return;
            case CombatBackendKind.InternalTactical:
                onInternal();
                return;
            default:
                onNone?.Invoke();
                return;
        }
    }

    public CombatBackendInvocationPlan BuildBackendInvocationPlan(CombatEngineKind engine, bool allowOverride)
        => engine switch
        {
            CombatEngineKind.BossModReborn => new(CombatBackendInvocationKind.BossMod, engine, false),
            CombatEngineKind.WrathCombo => new(CombatBackendInvocationKind.WrathCombo, engine, allowOverride),
            CombatEngineKind.RotationSolverReborn => new(CombatBackendInvocationKind.RotationSolverReborn, engine, allowOverride),
            CombatEngineKind.InternalTactical => new(CombatBackendInvocationKind.InternalTactical, engine, allowOverride),
            _ => new(CombatBackendInvocationKind.None, engine, false),
        };

    public IReadOnlyList<CombatBackendInvocationPlan> BuildBossModFallbackSequence(bool holdRotationSolverActivation)
    {
        var plans = new List<CombatBackendInvocationPlan>(3)
        {
            this.BuildBackendInvocationPlan(CombatEngineKind.InternalTactical, allowOverride: true),
        };

        if (!holdRotationSolverActivation)
        {
            plans.Add(this.BuildBackendInvocationPlan(CombatEngineKind.RotationSolverReborn, allowOverride: true));
        }

        plans.Add(this.BuildBackendInvocationPlan(CombatEngineKind.WrathCombo, allowOverride: true));
        return plans;
    }
}