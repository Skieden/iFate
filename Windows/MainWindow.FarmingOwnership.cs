namespace iFate.Windows;

public sealed partial class MainWindow
{
    // External farmer detection was removed on 2026-12-01: iFate no longer probes other
    // plugins' internals or changes its behaviour because of them. The signatures remain
    // so existing call sites compile unchanged; they now behave as if no external
    // farming controller is ever present.
    private string GetExternalFarmingOwner() => "";

    private bool YieldFarmingToExternalController() => false;
}
