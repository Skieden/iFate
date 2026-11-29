using System.Numerics;
using Dalamud.Game.ClientState.Fates;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const double FateBoundsRecoveryRetrySeconds = 1.25d;
    private const float FateBoundsRecoveryInteriorPadding = 6f;
    private const float FateBoundsRecoveryVerticalSearch = 24f;

    private void ProcessFateBoundsRecovery(FateInteractionState interaction, IFate liveFate, Vector3 playerPosition)
    {
        var now = DateTime.UtcNow;
        if (!interaction.FateBoundsRecoveryActive)
        {
            interaction.FateBoundsRecoveryActive = true;
            interaction.BoundsRecoveryPath.Reset();
            interaction.FateBoundsRecoverySyncPending = true;
            interaction.LastFateBoundsRecoveryAttemptUtc = DateTime.MinValue;

            this.ResetSharedCombatMobility(interaction, stopMovement: true);
            if (this.combatCoordinator.HasAnyActiveBackend(this.BuildCombatSessionSnapshot(interaction)))
            {
                this.StopAnyCombatSession(interaction, null, clearInteraction: false);
            }

            this.pluginLog?.Warning(
                "Player left the live FATE area for {FateName}; retaining the encounter and starting boundary recovery.",
                interaction.FateName);
        }

        if ((now - interaction.LastFateBoundsRecoveryAttemptUtc).TotalSeconds < FateBoundsRecoveryRetrySeconds)
        {
            return;
        }

        interaction.LastFateBoundsRecoveryAttemptUtc = now;
        var destination = this.ResolveFateBoundsRecoveryDestination(liveFate, interaction.Destination, playerPosition);
        if (interaction.BoundsRecoveryPath.ShouldContinue(this.IsCombatMovementPathActive(), destination, playerPosition, now))
            return;
        interaction.FateBoundsRecoveryDestination = destination;

        if (this.IsCombatMovementPathActive())
        {
            this.EnsureStopMovement("MainWindow.FateBoundsRecovery (refresh)");
        }

        if (!this.MovementAutomation.movementIpc.PathfindAndMoveTo(destination, flying: false))
        {
            this.SetRouteActionStatus(
                $"Could not start the return path into {interaction.FateName}; retrying.",
                new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        this.SetRouteActionStatus(
            $"Moved outside {interaction.FateName}; returning inside before re-syncing and re-arming combat.",
            new Vector4(0.84f, 0.76f, 0.50f, 1f));
        interaction.BoundsRecoveryPath.Started(destination, playerPosition, now);
    }

    private Vector3 ResolveFateBoundsRecoveryDestination(IFate liveFate, Vector3 interactionDestination, Vector3 playerPosition)
    {
        var center = liveFate.Position;
        var innerRadius = Math.Max(3f, liveFate.Radius - FateBoundsRecoveryInteriorPadding);
        var candidate = ClientInterop.GetFateSyncState().Current != liveFate.FateId
            ? center : ProjectInsideFateCircle(interactionDestination, center, innerRadius);

        var floor = this.MovementAutomation.movementIpc.PointOnFloor(candidate, allowUnlandable: false, verticalSearch: FateBoundsRecoveryVerticalSearch)
            ?? this.MovementAutomation.movementIpc.NearestPoint(candidate, innerRadius, FateBoundsRecoveryVerticalSearch);
        if (floor is { } snapped
            && Vector2.Distance(snapped.ToVector2(), center.ToVector2()) <= innerRadius)
        {
            return snapped;
        }

        var centerFloor = this.MovementAutomation.movementIpc.PointOnFloor(center, allowUnlandable: false, verticalSearch: FateBoundsRecoveryVerticalSearch)
            ?? this.MovementAutomation.movementIpc.NearestPoint(center, innerRadius, FateBoundsRecoveryVerticalSearch);
        return centerFloor ?? ProjectInsideFateCircle(playerPosition, center, innerRadius);
    }

    private static Vector3 ProjectInsideFateCircle(Vector3 point, Vector3 center, float radius)
    {
        var offset = new Vector2(point.X - center.X, point.Z - center.Z);
        if (offset.LengthSquared() <= radius * radius)
        {
            return point;
        }

        if (offset.LengthSquared() < 0.001f)
        {
            return center;
        }

        var projected = Vector2.Normalize(offset) * radius;
        return new Vector3(center.X + projected.X, center.Y, center.Z + projected.Y);
    }

    private bool CompleteFateBoundsRecovery(FateInteractionState interaction, IFate liveFate)
    {
        if (interaction.NpcDialogue.Active || this.IsAnyFateDialogOpen()) return false;
        this.EnsureStopMovement("MainWindow.FateBoundsRecovery (re-entered)");
        this.ClearAutomationSafetyLockout();

        if (interaction.FateBoundsRecoverySyncPending)
        {
            _ = this.TryEnsureFateSync(interaction, liveFate);
            if (!interaction.LevelSyncCompleted)
            {
                this.SetRouteActionStatus($"Returned inside {interaction.FateName}; waiting for confirmed sync before combat resumes.", new Vector4(.95f,.82f,.42f,1));
                return false;
            }

            interaction.FateBoundsRecoverySyncPending = false;
        }

        interaction.FateBoundsRecoveryActive = false;
        interaction.BoundsRecoveryPath.Reset();
        interaction.FateBoundsRecoveryDestination = Vector3.Zero;
        interaction.LastFateBoundsRecoveryAttemptUtc = DateTime.MinValue;

        var preferNpcInteraction = this.ShouldPreferNpcInteraction(
            interaction.FateKey,
            interaction.FateName,
            interaction.TerritoryTypeRowId,
            interaction.Destination);
        if (!this.TryActivateConfiguredCombatEngine(interaction, liveFate, preferNpcInteraction, force: true))
        {
            this.SetRouteActionStatus($"Back inside {interaction.FateName}; waiting for combat handoff.",new Vector4(.95f,.82f,.42f,1));
            return true;
        }
        this.SetRouteActionStatus(
            $"Returned inside {interaction.FateName}; FATE combat re-armed.",
            new Vector4(0.44f, 0.86f, 0.58f, 1f));
        this.pluginLog?.Information("Returned inside {FateName}; re-armed the configured combat engine.", interaction.FateName);
        return true;
    }
}
