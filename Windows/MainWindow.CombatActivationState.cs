using System.Numerics;
using iFate.Services.Combat;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private void ApplyBackendStartState(
        FateInteractionState interaction,
        string movementContext,
        bool hasLiveFate,
        Action<CombatBackendStartTimes> applyState)
    {
        var startTimes = this.combatBackendStateApply.CreateStartTimes(hasLiveFate);
        this.EnsureStopMovement(movementContext);
        applyState(startTimes);
    }

    internal void ApplyNativeBackendStartState(
        FateInteractionState interaction,
        string movementContext,
        Action<CombatBackendStartTimes> applyState)
    {
        var startTimes = this.combatBackendStateApply.CreateNativeStartTimes();
        this.EnsureStopMovement(movementContext);
        applyState(startTimes);
    }

    internal void PublishBackendActivationStatus(string routeMessage, string logTemplate, params object[] args)
    {
        this.SetRouteActionStatus(routeMessage, new Vector4(0.44f, 0.86f, 0.58f, 1f));
        this.pluginLog?.Information(logTemplate, args);
    }
}
