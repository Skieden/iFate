using Dalamud.Game.ClientState.Conditions;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private void AdoptCurrentFateWhenAttacked()
    {
        if (!this.configuration.EnableContinuousFateAutomation || this.activeFateInteraction is not null
            || !this.condition[ConditionFlag.InCombat] || this.objectTable.LocalPlayer is not { } player
            || player.IsDead || this.IsAutomationSafetyLockoutActive() || this.IsMountedOrMounting()) return;
        var current = ClientInterop.GetFateSyncState().Current;
        var fate = this.fateTable.FirstOrDefault(f => f is not null && f.FateId == current && f.Progress < 100 && this.fateTable.IsValid(f));
        if (fate is null) return;
        this.MovementAutomation.StopMovementInternal(clearRoute: true);
        _ = this.BeginFateInteractionAutomation(new MovementAutomationService.ActiveArrivalState(
            FateDisplayHelpers.BuildFateKey(fate), fate.Name.ToString(), fate.TerritoryType.RowId, player.Position, DateTime.UtcNow));
    }
}
