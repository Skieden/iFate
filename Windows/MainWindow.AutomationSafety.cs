using System.Numerics;
using Dalamud.Game.ClientState.Fates;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const double AutomationSafetyLockoutSeconds = 8d;
    private const double AutomationMissingLiveFateLockoutSeconds = 4d;
    internal const double RouteMissingLiveFateGraceSeconds = 5d;
    private const float FateAutomationSafetyRadiusPadding = 2f;

    private AutomationSafetyLockoutState? automationSafetyLockout;

    internal bool IsAutomationSafetyLockoutActive()
    {
        if (this.automationSafetyLockout is not { } lockout)
        {
            return false;
        }

        if (DateTime.UtcNow < lockout.ExpiresUtc)
        {
            return true;
        }

        this.automationSafetyLockout = null;
        return false;
    }

    internal void ClearAutomationSafetyLockout()
    {
        this.automationSafetyLockout = null;
    }

    internal bool ValidateAutomationRouteAndArrivalContext()
    {
        if (this.HasOwnedFateNpcDialogue) return true;
        var now = DateTime.UtcNow;

        if (this.MovementAutomation.activeRoute is { } route
            && this.MovementAutomation.activeRouteTeleport is null
            && this.clientState.TerritoryType == route.TerritoryTypeRowId)
        {
            if (route.Kind != MovementAutomationService.RouteAutomationKind.Fate)
            {
                // Fixed anchors do not use the FATE table, but encounter routes still expire.
                if (route.FateKey.StartsWith("occult:", StringComparison.Ordinal))
                {
                    this.RefreshOccultEncounters();
                    if (!this.occultEncounters.Any(e => $"occult:{e.Id}" == route.FateKey))
                        return this.EnterAutomationSafetyLockout("Encounter is no longer active; route stopped.", route.FateName);
                }
            }
            else
            {
                var liveRouteFate = this.GetLiveFateByKey(route.FateKey);
                if (liveRouteFate is not null)
                {
                    this.MovementAutomation.activeRoute = route with
                    {
                        FateName = liveRouteFate.Name.ToString(),
                        TerritoryTypeRowId = liveRouteFate.TerritoryType.RowId,
                        Destination = this.ResolveLiveFateRouteDestination(liveRouteFate),
                        LastLiveFateUtc = now,
                    };
                }
                else if ((now - route.LastLiveFateUtc).TotalSeconds >= RouteMissingLiveFateGraceSeconds)
                {
                    return this.EnterAutomationSafetyLockout(
                        $"Stopped routing to {route.FateName}; that FATE is no longer active.",
                        route.FateName);
                }
            }
        }

        if (this.MovementAutomation.activeArrival is { } arrival)
        {
            var liveArrivalFate = this.GetLiveFateByKey(arrival.FateKey);
            if (liveArrivalFate is not null)
            {
                this.MovementAutomation.activeArrival = arrival with
                {
                    FateName = liveArrivalFate.Name.ToString(),
                    TerritoryTypeRowId = liveArrivalFate.TerritoryType.RowId,
                    Destination = this.ResolveLiveFateRouteDestination(liveArrivalFate),
                    LastLiveFateUtc = now,
                };
            }
            else if ((now - arrival.LastLiveFateUtc).TotalSeconds >= RouteMissingLiveFateGraceSeconds)
            {
                return this.EnterAutomationSafetyLockout(
                    $"Stopped arrival automation for {arrival.FateName}; that FATE is no longer active.",
                    arrival.FateName);
            }
        }

        return true;
    }

    internal bool EnsureActiveFateInteractionContext(FateInteractionState interaction, Vector3 playerPosition, IFate? liveFate)
    {
        if (interaction.NpcDialogue.Active) return false;
        if (liveFate is not null)
        {
            interaction.LastLiveFateUtc = DateTime.UtcNow;
            var currentFate = ClientInterop.GetFateSyncState().Current;
            var inside = this.IsPlayerWithinActiveFateBounds(playerPosition, liveFate, interaction.Destination);
            var participating = liveFate.StartTimeEpoch == 0 || currentFate == liveFate.FateId;
            if (inside && participating)
            {
                if (interaction.FateBoundsRecoveryActive)
                {
                    return this.CompleteFateBoundsRecovery(interaction, liveFate);
                }

                return true;
            }

            // Mobs pulled us over the edge: finish the fight where we stand instead of walking away mid-combat.
            if (!interaction.FateBoundsRecoveryActive && this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat]
                && this.GetNearbyFateBattleTargets(interaction, liveFate, playerPosition).Count > 0)
            {
                if (inside) _ = this.TryEnsureFateSync(interaction, liveFate);
                return true;
            }

            this.ProcessFateBoundsRecovery(interaction, liveFate, playerPosition);
            return false;
        }

        var missingSinceUtc = interaction.LastLiveFateUtc == DateTime.MinValue
            ? interaction.ArmedUtc
            : interaction.LastLiveFateUtc;
        if ((DateTime.UtcNow - missingSinceUtc).TotalSeconds < AutomationMissingLiveFateLockoutSeconds)
        {
            return true;
        }

        return this.EnterAutomationSafetyLockout(
            $"Stopped automation for {interaction.FateName}; the target FATE is no longer active.",
            interaction.FateName);
    }

    internal bool IsPlayerWithinActiveFateBounds(Vector3 playerPosition, IFate liveFate, Vector3 destination)
    {
        var safetyRadius = Math.Max(3f, liveFate.Radius + FateAutomationSafetyRadiusPadding);
        var distanceToCenter = Vector2.Distance(playerPosition.ToVector2(), liveFate.Position.ToVector2());
        return distanceToCenter <= safetyRadius;
    }

    internal bool EnterAutomationSafetyLockout(string detail, string fateName)
    {
        var now = DateTime.UtcNow;
        var fateKey = this.activeFateInteraction?.FateKey
            ?? this.MovementAutomation.activeArrival?.FateKey
            ?? this.MovementAutomation.activeRoute?.FateKey;
        this.StopMovementInternal(clearRoute: true);
        this.DeferContinuousFateAutomation(fateKey, fateName, ContinuousFateAttemptCooldown, "safety lockout");
        this.automationSafetyLockout = new AutomationSafetyLockoutState(detail, fateName, now, now.AddSeconds(AutomationSafetyLockoutSeconds));
        this.SetRouteActionStatus(detail, new Vector4(0.92f, 0.42f, 0.42f, 1f));
        this.pluginLog?.Warning(detail);
        return false;
    }

    private sealed record AutomationSafetyLockoutState(string Detail, string FateName, DateTime StartedUtc, DateTime ExpiresUtc);
}
