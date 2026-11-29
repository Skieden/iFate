using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private readonly TeleportHandoffGuard teleportHandoff = new();

    private bool TickTeleportHandoff()
    {
        if (!this.clientState.IsLoggedIn) { this.teleportHandoff.Clear(); this.teleportManager.Clear(); return false; }
        var player = this.objectTable.LocalPlayer;
        var destination = this.teleportHandoff.Destination;
        var result = this.teleportHandoff.Observe(this.playerState.ContentId, player is not null,
            this.clientState.TerritoryType, player?.Position ?? Vector3.Zero,
            this.condition[ConditionFlag.Casting] || player?.IsCasting == true || ClientInterop.IsTeleportRequestActive(),
            this.condition[ConditionFlag.BetweenAreas] || this.condition[ConditionFlag.BetweenAreas51],
            DateTime.UtcNow, MovementAutomationService.RouteTeleportCompletionDistance);
        if (result is TeleportHandoffResult.Failed or TeleportHandoffResult.CharacterChanged)
        {
            this.teleportManager.Clear();
            this.StopEverythingFromUi("Teleport arrival was not confirmed");
            this.PauseFarmingRun();
            this.farmingRunStatus = $"Teleport to {destination?.Name ?? "destination"} was not confirmed; paused to prevent repeated requests. Resume when ready.";
            this.SetRouteActionStatus(this.farmingRunStatus, new Vector4(.92f, .42f, .42f, 1));
            return true;
        }
        return result == TeleportHandoffResult.Waiting;
    }
}
