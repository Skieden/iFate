using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Numerics;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using Dalamud.Bindings.ImGui;
using Dalamud.Data;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.Command;
using Dalamud.Game.Gui.NamePlate;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using iFate;
using iFate.Content;
using iFate.Services;
using iFate.Services.Combat;
using iFate.Services.Combat.Backends;
using iFate.Services.Persistence;
using Lumina.Excel.Sheets;
using static iFate.Windows.FateDisplayHelpers;
using Telepo = FFXIVClientStructs.FFXIV.Client.Game.UI.Telepo;

namespace iFate.Windows;

public sealed partial class MainWindow : Window, IDisposable
{
    internal void SetRouteActionStatus(string message, Vector4 color)
    {
        var messageChanged = !string.Equals(this.routeActionStatus, message, StringComparison.Ordinal);
        this.routeActionStatus = message;
        this.routeActionStatusColor = color;
        if (messageChanged)
        {
            this.RecordRouteStatusActivity(message);
        }

        if (messageChanged && ShouldCaptureStatusDiagnostic(color))
        {
            this.ReportRuntimeWarning("Route", message);
        }
    }

    private void ShareFateToChat(FateViewModel fate, bool includeNearestAetheryte)
    {
        using var activityScope = this.PushActivityContext(ActivityJournalOrigin.Manual, "Sharing", fate.Key, fate.Name);
        this.RecordManualActivity("Sharing", "Shared tracked FATE to chat", includeNearestAetheryte ? "Included nearest aetheryte hint." : "Map link only.", fate.Key, fate.Name);
        if (!this.TryBuildMapLink(fate, out var mapId, out var mapCoordinates, out _))
        {
            this.SetRouteActionStatus("I couldn't build a map link for that FATE.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        var builder = new SeStringBuilder()
            .AddText($"iFate route: {fate.Name} ")
            .AddMapLink(fate.TerritoryTypeRowId, mapId, mapCoordinates.X, mapCoordinates.Y, 0f);

        if (includeNearestAetheryte)
        {
            var nearest = this.GetNearestAetheryteHint(fate);
            if (nearest is not null)
            {
                builder.AddText($" | aetheryte: {nearest.Name} ({nearest.GilCost} gil)");
            }
        }

        this.chatGui.Print(builder.Build(), "iFate", null);
        this.SetRouteActionStatus("Shared the route in chat.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
    }

    private void TeleportToNearestAetheryte(AetheryteRouteHint nearest)
    {
        using var activityScope = this.PushActivityContext(ActivityJournalOrigin.Manual, "Teleport");
        this.RecordManualActivity("Teleport", "Teleport button pressed", $"Target aetheryte: {nearest.Name} ({nearest.GilCost} gil).");
        if (this.IsAtRouteAetheryte(nearest))
        {
            this.SetRouteActionStatus($"Already at {nearest.Name}; no teleport needed.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
            return;
        }

        if (this.IsTeleportOperationActive(out var busyDetail))
        {
            this.RecordManualActivity("Teleport", "Teleport blocked", busyDetail);
            this.SetRouteActionStatus(busyDetail, new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            this.SetRouteActionStatus("Your position hasn't loaded yet.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (!this.IsMounted() && !this.configuration.ForceWalking && this.CanMount())
        {
            this.teleportManager.ActiveManualTeleport = new ManualTeleportState(nearest, DateTime.MinValue, localPlayer.Position);
            if (!this.IsMountedOrMounting() && this.CanMount())
            {
                this.TryMountUp();
            }

            this.SetRouteActionStatus($"Mounting up before teleporting to {nearest.Name}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        if (!this.TryTeleportToAetheryte(nearest))
        {
            this.teleportManager.ActiveManualTeleport = new ManualTeleportState(nearest, DateTime.MinValue, localPlayer.Position);
            this.SetRouteActionStatus($"I couldn't start the teleport to {nearest.Name}.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        this.teleportManager.ActiveManualTeleport = new ManualTeleportState(nearest, DateTime.UtcNow, localPlayer.Position);
        this.SetRouteActionStatus($"Teleporting to {nearest.Name} for {nearest.GilCost} gil (mount-first).", new Vector4(0.84f, 0.76f, 0.50f, 1f));
    }

    internal unsafe bool TryTeleportToAetheryte(AetheryteRouteHint nearest)
    {
        var player = this.objectTable.LocalPlayer;
        if (this.teleportHandoff.IsPending || ClientInterop.IsTeleportRequestActive()
            || !this.clientState.IsLoggedIn || !this.playerState.IsLoaded
            || this.playerState.ContentId == 0 || player is null || player.IsDead
            || this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Casting] || player.IsCasting
            || this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas]
            || this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas51]
            || this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat]
            || this.MovementAutomation.movementIpc.IsLifestreamBusy()) return false;
        var navigation = this.MovementAutomation;
        if (navigation.movementIpc.IsPathRunning() || navigation.movementIpc.IsSimpleMovePathfindInProgress())
        {
            var ownPath = navigation.activeRoute is not null && navigation.routeNavigation.PlaybackStartedUtc != DateTime.MinValue
                || this.farmingOwnsNpcPath;
            // Never stop another controller's path to force a teleport.
            if (!ownPath) return false;
            navigation.ResetNavigationWork(forceStopPlayback: true);
            this.farmingOwnsNpcPath = false;
            if (navigation.movementIpc.IsPathRunning() || navigation.movementIpc.IsSimpleMovePathfindInProgress()) return false;
        }
        bool Accepted()
        {
            this.teleportHandoff.Begin(nearest, this.playerState.ContentId, this.clientState.TerritoryType, player.Position, DateTime.UtcNow);
            return true;
        }
        try
        {
            if (ClientInterop.TryTeleportToAetheryte(nearest.AetheryteId, out var nativeAvailable))
            {
                this.pluginLog?.Information("Teleport handoff started through Telepo for {AetheryteId} ({AetheryteName}).", nearest.AetheryteId, nearest.Name);
                return Accepted();
            }

            // Native rejection is not evidence that another backend should issue the same request.
            if (nativeAvailable) return false;

            if (this.MovementAutomation.movementIpc.ExecuteLifestreamTeleport(nearest.AetheryteId))
            {
                this.pluginLog?.Information("Teleport handoff started through Lifestream.Teleport for {AetheryteId} ({AetheryteName}).", nearest.AetheryteId, nearest.Name);
                return Accepted();
            }

            if (this.MovementAutomation.movementIpc.IsLifestreamAvailable()
                && !this.MovementAutomation.movementIpc.IsLifestreamBusy()
                && this.MovementAutomation.movementIpc.ExecuteLifestreamCommand(nearest.Name))
            {
                this.pluginLog?.Information("Teleport handoff started through Lifestream.ExecuteCommand for {AetheryteId} ({AetheryteName}).", nearest.AetheryteId, nearest.Name);
                return Accepted();
            }

            if (!string.IsNullOrWhiteSpace(nearest.TeleportCommand)
                && this.TryExecuteGameCommand(nearest.TeleportCommand))
            {
                this.pluginLog?.Information("Teleport handoff sent game command for {AetheryteId} ({AetheryteName}): {Command}.", nearest.AetheryteId, nearest.Name, nearest.TeleportCommand);
                return Accepted();
            }

            this.pluginLog?.Information("Teleport handoff failed for {AetheryteId} ({AetheryteName}); no teleport backend accepted it.", nearest.AetheryteId, nearest.Name);
            return false;
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "Failed to teleport to aetheryte {AetheryteId} ({AetheryteName}).", nearest.AetheryteId, nearest.Name);
            return false;
        }
    }

    private void TryProcessManualTeleport()
    {
        var activeTeleport = this.teleportManager.ActiveManualTeleport;
        if (activeTeleport is null)
        {
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return;
        }

        if (activeTeleport.StartedUtc == DateTime.MinValue)
        {
            var now = DateTime.UtcNow;
            if ((now - activeTeleport.RequestedUtc).TotalSeconds >= MovementAutomationService.RouteTeleportTimeoutSeconds)
            {
                this.teleportManager.Clear();
                this.SetRouteActionStatus("Teleport could not start before its deadline.", new Vector4(.92f, .42f, .42f, 1));
                return;
            }
            if (!this.IsMounted() && !this.configuration.ForceWalking
                && (now - activeTeleport.RequestedUtc).TotalSeconds < MovementAutomationService.RouteTeleportMountWaitSeconds)
            {
                if (!this.IsMountedOrMounting() && this.CanMount())
                {
                    this.TryMountUp();
                }

                return;
            }

            if ((now - activeTeleport.LastAttemptUtc).TotalSeconds < 2) return;
            this.teleportManager.ActiveManualTeleport = activeTeleport = activeTeleport with { LastAttemptUtc = now };
            if (!this.TryTeleportToAetheryte(activeTeleport.TeleportHint))
            {
                return;
            }

            this.teleportManager.ActiveManualTeleport = activeTeleport with
            {
                StartedUtc = DateTime.UtcNow,
                StartPosition = localPlayer.Position,
            };
            return;
        }

        var sameTerritory = this.clientState.TerritoryType == activeTeleport.TeleportHint.TerritoryTypeRowId;
        var playerWorld = new Vector2(localPlayer.Position.X, localPlayer.Position.Z);
        var nearPlannedAetheryte = sameTerritory
            && Vector2.Distance(playerWorld, activeTeleport.TeleportHint.WorldPosition) <= MovementAutomationService.RouteTeleportCompletionDistance;
        var movedFarEnough = sameTerritory
            && Vector3.Distance(localPlayer.Position, activeTeleport.StartPosition) >= MovementAutomationService.RouteTeleportCompletionDistance;
        if (nearPlannedAetheryte || movedFarEnough || (DateTime.UtcNow - activeTeleport.StartedUtc).TotalSeconds >= MovementAutomationService.RouteTeleportTimeoutSeconds)
        {
            this.teleportManager.Clear();
        }
    }

    internal bool IsTeleportOperationActive(out string detail)
    {
        if (this.teleportHandoff.Destination is { } destination)
        {
            detail = $"Waiting for teleport arrival at {destination.Name}.";
            return true;
        }
        this.TryProcessManualTeleport();

        if (this.MovementAutomation.activeRouteTeleport is { } routeTeleport)
        {
            detail = routeTeleport.CompletedUtc is null
                ? $"Teleport to {routeTeleport.TeleportHint.Name} is already under way."
                : $"Teleport handoff to {routeTeleport.TeleportHint.Name} is still finishing.";
            return true;
        }

        if (this.teleportManager.ActiveManualTeleport is { } manualTeleport)
        {
            detail = manualTeleport.StartedUtc == DateTime.MinValue
                ? $"Mounting up before teleporting to {manualTeleport.TeleportHint.Name}."
                : $"Teleport to {manualTeleport.TeleportHint.Name} is already under way.";
            return true;
        }

        detail = string.Empty;
        return false;
    }

    internal bool IsAtRouteAetheryte(AetheryteRouteHint nearest)
    {
        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null || this.clientState.TerritoryType != nearest.TerritoryTypeRowId)
        {
            return false;
        }

        var playerWorld = new Vector2(localPlayer.Position.X, localPlayer.Position.Z);
        return Vector2.Distance(playerWorld, nearest.WorldPosition) <= MovementAutomationService.RouteTeleportCompletionDistance;
    }

    private void OpenFateOnMap(FateViewModel fate)
    {
        using var activityScope = this.PushActivityContext(ActivityJournalOrigin.Manual, "Map", fate.Key, fate.Name);
        this.RecordManualActivity("Map", "Opened tracked FATE on map", fate.ZoneName, fate.Key, fate.Name);
        if (!this.TryBuildMapLink(fate, out _, out _, out var mapLink))
        {
            this.SetRouteActionStatus("I couldn't open the map for that FATE.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        this.gameGui.OpenMapWithMapLink(mapLink);
        this.SetRouteActionStatus("Opened the map for the tracked FATE.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
    }

}
