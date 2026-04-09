using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Utility;
using iFate.Content;
using iFate.Services;
using Lumina.Excel.Sheets;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private static readonly Regex AnimusObjectiveCoordinateRegex = new(@"x\s*(?<x>\d{1,2}(?:\.\d+)?)\s*,\s*y\s*(?<y>\d{1,2}(?:\.\d+)?)", RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Vector2[] AnimusEnemyRadarProbeOffsets =
    [
        Vector2.Zero,
        new(22f, 0f),
        new(-22f, 0f),
        new(0f, 22f),
        new(0f, -22f),
        new(16f, 16f),
        new(16f, -16f),
        new(-16f, 16f),
        new(-16f, -16f),
    ];

    private const float AnimusEnemyArrivalDistance = 12f;
    private const float AnimusEnemyAnchorSnapHorizontalRadius = 18f;
    private const float AnimusEnemyAnchorSnapVerticalRadius = 1024f;
    private const float AnimusEnemySearchRadius = 140f;
    private const float AnimusEnemyClusterRadius = 6f;
    private const float AnimusEnemyAnchorRoundTripTolerance = 1.75f;
    private const float AnimusEnemyRadarProbeMinimumSeparation = 10f;
    private const double AnimusEnemyStatusIntervalSeconds = 3d;
    private const double AnimusEnemyMoveRetrySeconds = 1d;
    private const double AnimusEnemyRetargetCooldownSeconds = 0.2d;
    private const double AnimusEnemyActionRetrySeconds = 0.2d;
    private const double AnimusEnemyAutoSyncIntervalSeconds = 1.5d;
    private const double AnimusEnemySessionTimeoutSeconds = 300d;
    private const double AnimusEnemyRadarProbeAdvanceSeconds = 4d;
    private const double AnimusEnemyRadarIdentityProfileTtlSeconds = 1800d;

    private ActiveAnimusEnemyAutomationState? activeAnimusEnemyAutomation;
    private readonly Dictionary<string, AnimusEnemyRadarIdentityProfile> animusEnemyRadarProfiles = new(StringComparer.OrdinalIgnoreCase);

    private sealed record AnimusEnemyRouteContext(
        string BookKey,
        string BookTitle,
        string ObjectiveProgressKey,
        string ObjectiveTitle,
        string ZoneName,
        uint TerritoryTypeRowId,
        Vector3 Destination,
        IReadOnlyList<Vector3> Destinations,
        string NormalizedObjectiveName);

    private sealed class AnimusEnemyRadarIdentityProfile
    {
        public HashSet<uint> BaseIds { get; } = [];

        public DateTime LastSeenUtc { get; set; }
    }

    private sealed class ActiveAnimusEnemyAutomationState
    {
        public required string BookKey { get; init; }

        public required string BookTitle { get; init; }

        public required string ObjectiveProgressKey { get; init; }

        public required string ObjectiveTitle { get; init; }

        public required string ZoneName { get; init; }

        public required uint TerritoryTypeRowId { get; init; }

        public Vector3 Destination { get; set; }

        public required IReadOnlyList<Vector3> SearchDestinations { get; init; }

        public int SearchDestinationIndex { get; set; }

        public DateTime LastSearchDestinationSwitchUtc { get; set; }

        public required string NormalizedObjectiveName { get; init; }

        public HashSet<uint> LearnedBaseIds { get; } = [];

        public HashSet<uint> PendingBaseIds { get; } = [];

        public required DateTime ArmedUtc { get; init; }

        public DateTime LastStatusUtc { get; set; }

        public DateTime LastRetargetUtc { get; set; }

        public DateTime LastMoveAttemptUtc { get; set; }

        public DateTime LastActionAttemptUtc { get; set; }

        public DateTime LastNotebookSyncUtc { get; set; }

        public bool MoveActive { get; set; }

        public IntPtr TargetAddress { get; set; }

        public string TargetName { get; set; } = string.Empty;

        public uint LastActionId { get; set; }

        public string LastActionLabel { get; set; } = string.Empty;

        public int LastNearbyMatchCount { get; set; }

        public float LastTargetScore { get; set; }

        public int LastVisibleRadarMatchCount { get; set; }

        public int LastExactRadarMatchCount { get; set; }
    }

    private readonly record struct AnimusEnemyTargetCandidate(
        IBattleChara Target,
        float Score,
        int NearbyMatchCount,
        float DistanceToPlayer,
        float DistanceToDestination,
        bool ExactIdentityMatch);

    private bool HasAnimusEnemyBookAutomationArmed()
        => this.activeAnimusEnemyAutomation is not null || this.activeRoute is { Kind: RouteAutomationKind.AnimusEnemy };

    private void StopAnimusEnemyBookAutomationFromUi()
    {
        if (!this.HasAnimusEnemyBookAutomationArmed())
        {
            return;
        }

        this.StopMovementInternal(clearRoute: true);
        this.SetRouteActionStatus("Stopped the active Animus enemy automation.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
    }

    private bool CanArmAnimusEnemyObjectiveAutomation(AnimusBookDefinition book, AnimusObjectiveDefinition objective, out string detail)
    {
        detail = string.Empty;

        if (objective.Kind != AnimusObjectiveKind.Enemy)
        {
            detail = "Route + kill only applies to monster objectives.";
            return false;
        }

        if (!this.IsAnimusBookUnlocked(book))
        {
            detail = $"{book.Title} is still locked in the planner; finish {this.GetAnimusBookUnlockLabel(book)} first.";
            return false;
        }

        // Allow arming Route + kill even if the recorded kill count is already met.
        // Leaving the check out keeps the UI action available so users can re-run routing or resync as desired.

        if (!this.TryRequireMatchingActiveAnimusBook(book, out detail))
        {
            return false;
        }

        if (!this.HasLiveRelicNoteData())
        {
            detail = $"Live relic-note data is unavailable for {book.Title}. Hold that book as the active Animus book before starting Route + kill.";
            return false;
        }

        if (this.GetCurrentNativeCombatProfile() is null)
        {
            detail = "The current job does not have an internal combat profile yet, so Route + kill cannot clear this monster objective.";
            return false;
        }

        return this.TryResolveAnimusEnemyRouteContext(book, objective, out _, out detail);
    }

    private bool TryRequireMatchingActiveAnimusBook(AnimusBookDefinition book, out string detail)
    {
        detail = string.Empty;
        this.SyncInventoryProgress();

        var detectedActiveBooks = this.GetDetectedActiveAnimusBooks();
        if (detectedActiveBooks.Count == 0)
        {
            detail = $"Hold {book.Title} as the active Animus book before Route + kill can sync monster progress.";
            return false;
        }

        if (detectedActiveBooks.Count > 1)
        {
            detail = $"Route + kill needs exactly one detected Animus book so live note sync stays pinned to the right planner book. Stow the extras, then keep only {book.Title} accessible.";
            return false;
        }

        var detectedBook = detectedActiveBooks[0].Book;
        if (!string.Equals(detectedBook.BookKey, book.BookKey, StringComparison.OrdinalIgnoreCase))
        {
            detail = $"Route + kill is armed for {book.Title}, but the detected active book is {detectedBook.Title}. Switch to the matching book first.";
            return false;
        }

        return true;
    }

    private void TryArmAnimusEnemyObjectiveAutomation(AnimusBookDefinition book, AnimusObjectiveDefinition objective)
    {
        if (objective.Kind != AnimusObjectiveKind.Enemy)
        {
            return;
        }

        if (!this.CanArmAnimusEnemyObjectiveAutomation(book, objective, out var prerequisiteDetail))
        {
            this.SetRouteActionStatus(prerequisiteDetail, new Vector4(0.98f, 0.45f, 0.38f, 1f));
            return;
        }

        if (!this.TrySyncAnimusBookProgressFromLiveNote(book, showFeedback: false, out var syncStatus))
        {
            this.SetRouteActionStatus(syncStatus, new Vector4(0.98f, 0.45f, 0.38f, 1f));
            return;
        }

        // If the objective is already recorded as complete, still allow the route to start.
        // The automation loop will immediately detect completion and clear itself if no work is necessary.

        if (!this.TryResolveAnimusEnemyRouteContext(book, objective, out var context, out var detail))
        {
            this.SetRouteActionStatus(detail, new Vector4(0.98f, 0.45f, 0.38f, 1f));
            return;
        }

        this.DisableContinuousFateAutomation();
        this.SetSelectedAnimusBook(book.BookKey);
        this.activeAnimusEnemyAutomation = null;
        this.StartRouteToAnimusEnemyObjective(context);
    }

    private void StartRouteToAnimusEnemyObjective(AnimusEnemyRouteContext context)
    {
        using var activityScope = this.PushActivityContext(ActivityJournalOrigin.Manual, "Routing", context.ObjectiveProgressKey, context.ObjectiveTitle);
        this.RecordManualActivity("Routing", "Animus enemy route requested", $"{context.ObjectiveTitle} in {context.ZoneName}.", context.ObjectiveProgressKey, context.ObjectiveTitle);
        this.ClearAutomationSafetyLockout();

        if (!this.configuration.UseNavigation)
        {
            this.SetRouteActionStatus("Navigation is off in Controls.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (!this.movementIpc.IsVnavmeshReady())
        {
            this.SetRouteActionStatus("vnavmesh isn't ready yet.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            this.SetRouteActionStatus("Your position hasn't loaded yet.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        context = this.RefreshAnimusEnemyRouteContextDestination(context);

        if (this.IsTeleportOperationActive(out var busyDetail))
        {
            this.RecordManualActivity("Routing", "Animus enemy route blocked by active teleport", busyDetail, context.ObjectiveProgressKey, context.ObjectiveTitle);
            this.SetRouteActionStatus(busyDetail, new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        var routePlan = this.AssessRouteStartPlan(context.TerritoryTypeRowId, context.Destination);
        if (routePlan.Mode == RouteStartMode.Unreachable)
        {
            this.SetRouteActionStatus($"{context.ObjectiveTitle} is in another zone, and I couldn't find an unlocked aetheryte for it.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        this.ResetNavigationWork();
        this.activeArrival = null;
        if (this.activeFateInteraction is { } activeInteraction)
        {
            this.FinalizeCombatLearningAttempt(activeInteraction, completed: false, DateTime.UtcNow);
        }

        this.activeFateInteraction = null;
        this.activeRouteTeleport = null;
        this.activeRoute = new ActiveRouteState(
            context.ObjectiveProgressKey,
            context.ObjectiveTitle,
            context.TerritoryTypeRowId,
            context.Destination,
            DateTime.UtcNow,
            RouteAutomationKind.AnimusEnemy,
            context,
            DateTime.MinValue);
        this.ResetRouteRetryBackoff();
        this.ClearRouteStallHistory();
        this.lastRouteKickUtc = DateTime.MinValue;
        this.lastNavigationProgressPosition = localPlayer.Position;
        this.lastNavigationProgressUtc = DateTime.UtcNow;

        if (this.pendingPostFateMount is not null && !this.IsMounted())
        {
            this.SetRouteActionStatus($"Still finishing the post-fate mount before heading to {context.ObjectiveTitle}.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        if (routePlan.UseTeleport && routePlan.TeleportHint is not null)
        {
            if (this.IsAtRouteAetheryte(routePlan.TeleportHint))
            {
                this.SetRouteActionStatus($"Already at {routePlan.TeleportHint.Name}; heading to {context.ObjectiveTitle} from here.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
            }
            else if (this.TryBeginRouteTeleport(routePlan))
            {
                return;
            }

            if (routePlan.Mode == RouteStartMode.TeleportRequired)
            {
                this.activeRoute = null;
                this.SetRouteActionStatus($"Couldn't start the teleport to {routePlan.TeleportHint.Name}, so I canceled the route.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
                return;
            }

            this.SetRouteActionStatus($"Couldn't start the teleport to {routePlan.TeleportHint.Name}, so I'm heading out from here instead.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }
        else
        {
            this.SetRouteActionStatus($"Heading to {context.ObjectiveTitle}.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
        }

        this.EnsureRouteNavigation();
    }

    private void BeginAnimusEnemyAutomation(AnimusEnemyRouteContext context)
    {
        context = this.RefreshAnimusEnemyRouteContextDestination(context);
        var searchDestinations = this.BuildAnimusEnemyRadarSearchDestinations(context.Destinations);
        if (searchDestinations.Count == 0)
        {
            searchDestinations = [context.Destination];
        }

        this.activeAnimusEnemyAutomation = new ActiveAnimusEnemyAutomationState
        {
            BookKey = context.BookKey,
            BookTitle = context.BookTitle,
            ObjectiveProgressKey = context.ObjectiveProgressKey,
            ObjectiveTitle = context.ObjectiveTitle,
            ZoneName = context.ZoneName,
            TerritoryTypeRowId = context.TerritoryTypeRowId,
            Destination = searchDestinations[0],
            SearchDestinations = searchDestinations,
            SearchDestinationIndex = 0,
            LastSearchDestinationSwitchUtc = DateTime.MinValue,
            NormalizedObjectiveName = context.NormalizedObjectiveName,
            ArmedUtc = DateTime.UtcNow,
            LastStatusUtc = DateTime.MinValue,
            LastRetargetUtc = DateTime.MinValue,
            LastMoveAttemptUtc = DateTime.MinValue,
            LastActionAttemptUtc = DateTime.MinValue,
            LastNotebookSyncUtc = DateTime.MinValue,
        };

        this.RestoreAnimusEnemyRadarIdentityProfile(this.activeAnimusEnemyAutomation);
    }

    private void ProcessAnimusEnemyAutomation()
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        var state = this.activeAnimusEnemyAutomation;
        if (state is null)
        {
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (!this.clientState.IsLoggedIn || localPlayer is null)
        {
            return;
        }

        if (this.clientState.TerritoryType != state.TerritoryTypeRowId)
        {
            this.ClearActiveAnimusEnemyAutomation($"Stopped {state.ObjectiveTitle}; you left {state.ZoneName}.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if ((DateTime.UtcNow - state.ArmedUtc).TotalSeconds >= AnimusEnemySessionTimeoutSeconds)
        {
            this.ClearActiveAnimusEnemyAutomation($"Timed out the Animus enemy sweep for {state.ObjectiveTitle}.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if (!this.TryResolveAnimusEnemyObjective(state.BookKey, state.ObjectiveProgressKey, out var book, out var objective))
        {
            this.ClearActiveAnimusEnemyAutomation($"Stopped {state.ObjectiveTitle}; its Animus objective could no longer be resolved.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        if ((DateTime.UtcNow - state.LastNotebookSyncUtc).TotalSeconds >= AnimusEnemyAutoSyncIntervalSeconds)
        {
            state.LastNotebookSyncUtc = DateTime.UtcNow;
            if (!this.TrySyncAnimusBookProgressFromLiveNote(book, showFeedback: false, out var syncStatus))
            {
                this.ClearActiveAnimusEnemyAutomation(syncStatus, new Vector4(0.92f, 0.42f, 0.42f, 1f));
                return;
            }
        }

        var current = this.GetAnimusObjectiveCurrent(objective);
        if (current >= objective.TargetCount)
        {
            this.ClearActiveAnimusEnemyAutomation($"Finished {objective.Title} for {book.Title}.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
            return;
        }

        if (this.IsMountedOrMounting() || this.IsInFlight() || this.IsDiving())
        {
            this.movementIpc.StopPath();
            this.TryDismount();
            this.ReportAnimusEnemyAutomationStatus(state, $"Near {state.ObjectiveTitle}; landing before the kill sweep starts.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        var profile = this.GetCurrentNativeCombatProfile();
        if (profile is null)
        {
            this.ClearActiveAnimusEnemyAutomation("The current job does not have an internal combat profile yet, so Animus enemy automation cannot kill this target.", new Vector4(0.92f, 0.42f, 0.42f, 1f));
            return;
        }

        var targetCandidate = this.FindAnimusEnemyTarget(state, localPlayer.Position);
        if (targetCandidate is null)
        {
            state.TargetAddress = IntPtr.Zero;
            state.TargetName = string.Empty;
            state.LastNearbyMatchCount = 0;
            state.LastTargetScore = 0f;

            var distanceToAnchor = Vector2.Distance(new Vector2(localPlayer.Position.X, localPlayer.Position.Z), new Vector2(state.Destination.X, state.Destination.Z));
            if (distanceToAnchor <= AnimusEnemyArrivalDistance + 2f && this.TryAdvanceAnimusEnemyRadarProbe(state))
            {
                distanceToAnchor = Vector2.Distance(new Vector2(localPlayer.Position.X, localPlayer.Position.Z), new Vector2(state.Destination.X, state.Destination.Z));
            }

            if (distanceToAnchor > AnimusEnemyArrivalDistance + 2f)
            {
                _ = this.TryMoveToAnimusEnemyTarget(state, localPlayer.Position, state.Destination, AnimusEnemyArrivalDistance);
            }

            var radarDetail = state.LastVisibleRadarMatchCount > 0
                ? state.LastExactRadarMatchCount > 0
                    ? $" Radar lock: {state.LastExactRadarMatchCount} exact match(es) visible."
                    : $" Radar sees {state.LastVisibleRadarMatchCount} name match(es)."
                : string.Empty;
            this.ReportAnimusEnemyAutomationStatus(
                state,
                $"Scanning {state.ZoneName} for {state.ObjectiveTitle} ({current}/{objective.TargetCount} kills). Probe {state.SearchDestinationIndex + 1}/{state.SearchDestinations.Count}.{radarDetail}",
                new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        state.TargetAddress = targetCandidate.Value.Target.Address;
        state.TargetName = targetCandidate.Value.Target.Name.ToString();
        state.LastNearbyMatchCount = targetCandidate.Value.NearbyMatchCount;
        state.LastTargetScore = targetCandidate.Value.Score;

        if ((DateTime.UtcNow - state.LastRetargetUtc).TotalSeconds >= AnimusEnemyRetargetCooldownSeconds)
        {
            _ = this.TrySetNativeCombatTarget(targetCandidate.Value.Target);
            state.LastRetargetUtc = DateTime.UtcNow;
        }

        var actionChoice = this.ResolveAnimusEnemyActionChoice(profile, targetCandidate.Value.Target, targetCandidate.Value.NearbyMatchCount, targetCandidate.Value.DistanceToPlayer);
        var desiredRange = ResolveNativeCombatDesiredRange(profile, actionChoice);
        if (!this.IsTargetWithinNativeCombatRange(localPlayer.Position, targetCandidate.Value.Target.Position, desiredRange))
        {
            _ = this.TryMoveToAnimusEnemyTarget(state, localPlayer.Position, targetCandidate.Value.Target.Position, desiredRange);
            this.ReportAnimusEnemyAutomationStatus(state, $"Closing on {state.TargetName} for {state.ObjectiveTitle} ({current}/{objective.TargetCount} kills).", new Vector4(0.84f, 0.76f, 0.50f, 1f));
            return;
        }

        if (state.MoveActive && (this.movementIpc.IsPathRunning() || this.movementIpc.IsSimpleMovePathfindInProgress()))
        {
            this.movementIpc.StopPath();
        }

        state.MoveActive = false;
        if (actionChoice is not null
            && (DateTime.UtcNow - state.LastActionAttemptUtc).TotalSeconds >= AnimusEnemyActionRetrySeconds
            && this.TryUseNativeCombatAction(actionChoice.Value.ActionId, targetCandidate.Value.Target.GameObjectId))
        {
            state.LastActionAttemptUtc = DateTime.UtcNow;
            state.LastActionId = actionChoice.Value.ActionId;
            state.LastActionLabel = actionChoice.Value.Label;
        }

        var actionSuffix = state.LastActionId == 0 ? "" : $" Last action: {state.LastActionLabel}.";
        var radarSuffix = targetCandidate.Value.ExactIdentityMatch ? " Radar lock confirmed." : string.Empty;
        this.ReportAnimusEnemyAutomationStatus(
            state,
            $"Sweeping {state.ObjectiveTitle} ({current}/{objective.TargetCount} kills). Target: {state.TargetName} at {targetCandidate.Value.DistanceToPlayer:0.#}y.{actionSuffix}{radarSuffix}",
            new Vector4(0.52f, 0.82f, 0.95f, 1f));
    }

    private void ReportAnimusEnemyAutomationStatus(ActiveAnimusEnemyAutomationState state, string message, Vector4 color)
    {
        if ((DateTime.UtcNow - state.LastStatusUtc).TotalSeconds < AnimusEnemyStatusIntervalSeconds
            && string.Equals(this.routeActionStatus, message, StringComparison.Ordinal))
        {
            return;
        }

        state.LastStatusUtc = DateTime.UtcNow;
        this.SetRouteActionStatus(message, color);
    }

    private void ClearActiveAnimusEnemyAutomation(string? status, Vector4 color)
    {
        if (this.activeAnimusEnemyAutomation is null)
        {
            return;
        }

        if (this.activeAnimusEnemyAutomation.MoveActive || this.movementIpc.IsPathRunning() || this.movementIpc.IsSimpleMovePathfindInProgress())
        {
            this.movementIpc.StopPath();
        }

        this.activeAnimusEnemyAutomation = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            this.SetRouteActionStatus(status, color);
        }
    }

    private AnimusEnemyRouteContext RefreshAnimusEnemyRouteContextDestination(AnimusEnemyRouteContext context)
    {
        if (!this.TryResolveAnimusEnemyObjective(context.BookKey, context.ObjectiveProgressKey, out _, out var objective))
        {
            return context;
        }

        if (!this.TryResolveAnimusEnemyObjectiveDestinations(objective, out var territoryTypeRowId, out var destinations, out _)
            || destinations.Count == 0)
        {
            return context;
        }

        return context with
        {
            TerritoryTypeRowId = territoryTypeRowId,
            Destinations = destinations,
            Destination = this.SelectAnimusEnemyDestination(destinations, territoryTypeRowId),
        };
    }

    private bool TryResolveAnimusEnemyRouteContext(AnimusBookDefinition book, AnimusObjectiveDefinition objective, out AnimusEnemyRouteContext context, out string detail)
    {
        context = null!;

        if (!this.TryResolveAnimusEnemyObjectiveDestinations(objective, out var territoryTypeRowId, out var destinations, out detail))
        {
            return false;
        }

        context = new AnimusEnemyRouteContext(
            book.BookKey,
            book.Title,
            objective.ProgressKey,
            objective.Title,
            objective.ZoneName,
            territoryTypeRowId,
            this.SelectAnimusEnemyDestination(destinations, territoryTypeRowId),
            destinations,
            NormalizeAnimusAutomationText(objective.Title));
        detail = string.Empty;
        return true;
    }

    private bool TryResolveAnimusEnemyObjectiveDestinations(AnimusObjectiveDefinition objective, out uint territoryTypeRowId, out List<Vector3> destinations, out string detail)
    {
        territoryTypeRowId = 0;
        destinations = [];

        if (AnimusEnemyRouteCatalog.TryFind(objective.ProgressKey, out var routeDefinition))
        {
            territoryTypeRowId = routeDefinition.TerritoryTypeRowId;
            destinations = this.ResolveAnimusEnemyDestinations(routeDefinition);
            if (destinations.Count > 0)
            {
                detail = string.Empty;
                return true;
            }

            this.pluginLog?.Warning("Structured Animus enemy route resolution failed for {ObjectiveProgressKey}; falling back to detail parsing.", objective.ProgressKey);
        }

        territoryTypeRowId = this.ResolveTerritoryTypeRowId(objective.ZoneName);
        if (territoryTypeRowId == 0)
        {
            detail = $"Couldn't resolve the zone for {objective.Title}.";
            return false;
        }

        destinations = this.ResolveAnimusEnemyDestinations(territoryTypeRowId, objective.Detail);
        if (destinations.Count == 0)
        {
            detail = $"Couldn't resolve route coordinates for {objective.Title}.";
            return false;
        }

        detail = string.Empty;
        return true;
    }

    private bool TryResolveAnimusEnemyObjective(string bookKey, string progressKey, out AnimusBookDefinition book, out AnimusObjectiveDefinition objective)
    {
        book = null!;
        objective = null!;

        book = AnimusBookCatalog.FindBook(bookKey)!;
        if (book is null)
        {
            return false;
        }

        objective = book.Objectives.FirstOrDefault(candidate => string.Equals(candidate.ProgressKey, progressKey, StringComparison.OrdinalIgnoreCase))!;
        return objective is not null;
    }

    private List<Vector3> ResolveAnimusEnemyDestinations(uint territoryTypeRowId, string detail)
    {
        var destinations = new List<Vector3>();
        foreach (Match match in AnimusObjectiveCoordinateRegex.Matches(detail))
        {
            if (!float.TryParse(match.Groups["x"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var mapX)
                || !float.TryParse(match.Groups["y"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var mapY))
            {
                continue;
            }

            if (!this.TryConvertAnimusMapCoordinatesToWorld(territoryTypeRowId, 0u, mapX, mapY, out var destination))
            {
                continue;
            }

            destinations.Add(destination);
        }

        return destinations;
    }

    private List<Vector3> ResolveAnimusEnemyDestinations(AnimusEnemyRouteDefinition route)
    {
        var destinations = new List<Vector3>(route.Anchors.Count);
        foreach (var anchor in route.Anchors)
        {
            if (!this.TryConvertAnimusMapCoordinatesToWorld(route.TerritoryTypeRowId, route.MapRowId, anchor.MapX, anchor.MapY, out var destination))
            {
                continue;
            }

            destinations.Add(destination);
        }

        return destinations;
    }

    private Vector3 SelectAnimusEnemyDestination(IReadOnlyList<Vector3> destinations, uint territoryTypeRowId)
    {
        if (destinations.Count == 1)
        {
            return destinations[0];
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null || this.clientState.TerritoryType != territoryTypeRowId)
        {
            return destinations
                .Select(destination => new
                {
                    Destination = destination,
                    RoutePlan = this.AssessRouteStartPlan(territoryTypeRowId, destination),
                })
                .OrderBy(candidate => candidate.RoutePlan.Mode == RouteStartMode.Unreachable
                    ? float.MaxValue
                    : candidate.RoutePlan.UseTeleport ? candidate.RoutePlan.TeleportDistance : candidate.RoutePlan.DirectDistance)
                .ThenBy(candidate => candidate.RoutePlan.UseTeleport ? candidate.RoutePlan.TeleportHint?.GilCost ?? uint.MaxValue : 0u)
                .ThenBy(candidate => candidate.RoutePlan.UseTeleport ? 1 : 0)
                .First()
                .Destination;
        }

        return destinations
            .OrderBy(destination => Vector3.DistanceSquared(destination, localPlayer.Position))
            .First();
    }

    private Vector3? TryResolveAnimusEnemyGroundPoint(Vector3 rawPosition, float horizontalSearchRadius)
    {
        var groundedPosition = this.movementIpc.PointOnFloor(rawPosition, allowUnlandable: false, verticalSearch: AnimusEnemyAnchorSnapVerticalRadius);
        if (groundedPosition is not null)
        {
            return groundedPosition;
        }

        var nearestPosition = this.movementIpc.NearestPoint(rawPosition, horizontalSearchRadius, AnimusEnemyAnchorSnapVerticalRadius);
        if (nearestPosition is null)
        {
            return null;
        }

        return this.movementIpc.PointOnFloor(nearestPosition.Value, allowUnlandable: false, verticalSearch: AnimusEnemyAnchorSnapVerticalRadius)
            ?? nearestPosition;
    }

    private bool TryConvertAnimusMapCoordinatesToWorld(uint territoryTypeRowId, uint mapRowId, float mapX, float mapY, out Vector3 worldPosition)
    {
        worldPosition = Vector3.Zero;

        var territorySheet = this.dataManager.GetExcelSheet<TerritoryType>();
        var mapSheet = this.dataManager.GetExcelSheet<Map>();
        if (territorySheet is null || mapSheet is null)
        {
            return false;
        }

        var territory = territorySheet.GetRow(territoryTypeRowId);
        if (territory.RowId != territoryTypeRowId)
        {
            return false;
        }

        var resolvedMapRowId = mapRowId != 0 ? mapRowId : territory.Map.RowId;
        if (resolvedMapRowId == 0)
        {
            return false;
        }

        var map = mapSheet.GetRow(resolvedMapRowId);
        if (map.RowId != resolvedMapRowId || map.SizeFactor == 0)
        {
            return false;
        }

        var worldX = ConvertAnimusMapCoordinateToWorld(mapX, map.SizeFactor, map.OffsetX);
        var worldZ = ConvertAnimusMapCoordinateToWorld(mapY, map.SizeFactor, map.OffsetY);
        var seedY = this.clientState.TerritoryType == territoryTypeRowId
            ? this.objectTable.LocalPlayer?.Position.Y ?? 0f
            : 0f;
        var rawDestination = new Vector3(worldX, seedY, worldZ);

        if (this.clientState.TerritoryType != territoryTypeRowId)
        {
            worldPosition = rawDestination;
            return true;
        }

        var snappedDestination = this.TryResolveAnimusEnemyGroundPoint(rawDestination, AnimusEnemyAnchorSnapHorizontalRadius);
        if (snappedDestination is null)
        {
            return false;
        }

        worldPosition = SelectBestAnimusResolvedDestination(map, mapX, mapY, rawDestination, snappedDestination.Value);
        return true;
    }

    private static Vector3 SelectBestAnimusResolvedDestination(Map map, float expectedMapX, float expectedMapY, Vector3 rawDestination, Vector3 snappedDestination)
    {
        var expectedMapPosition = new Vector2(expectedMapX, expectedMapY);
        var snappedMapPosition = MapUtil.WorldToMap(new Vector2(snappedDestination.X, snappedDestination.Z), map);
        if (Vector2.Distance(snappedMapPosition, expectedMapPosition) <= AnimusEnemyAnchorRoundTripTolerance)
        {
            return snappedDestination;
        }

        return new Vector3(rawDestination.X, snappedDestination.Y, rawDestination.Z);
    }

    private static float ConvertAnimusMapCoordinateToWorld(float mapCoordinate, uint scale, int offset)
    {
        return ((mapCoordinate - 1f - (2048f / scale)) / 0.02f) - offset;
    }

    private IReadOnlyList<Vector3> BuildAnimusEnemyRadarSearchDestinations(IReadOnlyList<Vector3> anchorDestinations)
    {
        if (anchorDestinations.Count == 0)
        {
            return [];
        }

        var playerPosition = this.objectTable.LocalPlayer?.Position;
        var orderedAnchors = playerPosition is null
            ? anchorDestinations
            : anchorDestinations.OrderBy(destination => Vector3.DistanceSquared(destination, playerPosition.Value)).ToList();

        var probes = new List<Vector3>();
        foreach (var anchor in orderedAnchors)
        {
            foreach (var probe in this.BuildAnimusEnemyRadarProbesForAnchor(anchor))
            {
                if (probes.Any(existing => Vector2.DistanceSquared(existing.ToVector2(), probe.ToVector2()) <= AnimusEnemyRadarProbeMinimumSeparation * AnimusEnemyRadarProbeMinimumSeparation))
                {
                    continue;
                }

                probes.Add(probe);
            }
        }

        return probes;
    }

    private IEnumerable<Vector3> BuildAnimusEnemyRadarProbesForAnchor(Vector3 anchor)
    {
        foreach (var offset in AnimusEnemyRadarProbeOffsets)
        {
            var rawProbe = new Vector3(anchor.X + offset.X, anchor.Y, anchor.Z + offset.Y);
            var groundedProbe = this.TryResolveAnimusEnemyGroundPoint(rawProbe, AnimusEnemyAnchorSnapHorizontalRadius);
            if (groundedProbe is not null)
            {
                yield return groundedProbe.Value;
            }
        }
    }

    private bool TryAdvanceAnimusEnemyRadarProbe(ActiveAnimusEnemyAutomationState state)
    {
        if (state.SearchDestinations.Count <= 1
            || (DateTime.UtcNow - state.LastSearchDestinationSwitchUtc).TotalSeconds < AnimusEnemyRadarProbeAdvanceSeconds)
        {
            return false;
        }

        var nextIndex = (state.SearchDestinationIndex + 1) % state.SearchDestinations.Count;
        if (nextIndex == state.SearchDestinationIndex)
        {
            return false;
        }

        if (state.MoveActive || this.movementIpc.IsPathRunning() || this.movementIpc.IsSimpleMovePathfindInProgress())
        {
            this.movementIpc.StopPath();
        }

        state.SearchDestinationIndex = nextIndex;
        state.Destination = state.SearchDestinations[nextIndex];
        state.LastSearchDestinationSwitchUtc = DateTime.UtcNow;
        state.MoveActive = false;
        return true;
    }

    private void RestoreAnimusEnemyRadarIdentityProfile(ActiveAnimusEnemyAutomationState state)
    {
        if (!this.animusEnemyRadarProfiles.TryGetValue(state.ObjectiveProgressKey, out var profile))
        {
            return;
        }

        if (profile.BaseIds.Count == 0
            || (DateTime.UtcNow - profile.LastSeenUtc).TotalSeconds > AnimusEnemyRadarIdentityProfileTtlSeconds)
        {
            this.animusEnemyRadarProfiles.Remove(state.ObjectiveProgressKey);
            return;
        }

        foreach (var baseId in profile.BaseIds)
        {
            state.PendingBaseIds.Add(baseId);
        }
    }

    private bool TryRevalidateAnimusEnemyIdentity(ActiveAnimusEnemyAutomationState state, IBattleChara candidate, bool exactNameMatch)
    {
        if (!exactNameMatch
            || candidate.BaseId == 0
            || !state.PendingBaseIds.Remove(candidate.BaseId))
        {
            return false;
        }

        state.LearnedBaseIds.Add(candidate.BaseId);
        if (this.animusEnemyRadarProfiles.TryGetValue(state.ObjectiveProgressKey, out var profile))
        {
            profile.LastSeenUtc = DateTime.UtcNow;
        }

        this.pluginLog?.Information(
            "Animus radar revalidated identity for {ObjectiveProgressKey}: baseId={BaseId}, name={Name}",
            state.ObjectiveProgressKey,
            candidate.BaseId,
            candidate.Name);
        return true;
    }

    private bool TryLearnAnimusEnemyIdentity(ActiveAnimusEnemyAutomationState state, IBattleChara candidate, bool exactNameMatch)
    {
        if (!exactNameMatch || candidate.BaseId == 0)
        {
            return false;
        }

        state.PendingBaseIds.Remove(candidate.BaseId);
        var learned = state.LearnedBaseIds.Add(candidate.BaseId);

        if (!learned)
        {
            return false;
        }

        if (!this.animusEnemyRadarProfiles.TryGetValue(state.ObjectiveProgressKey, out var profile))
        {
            profile = new AnimusEnemyRadarIdentityProfile();
            this.animusEnemyRadarProfiles[state.ObjectiveProgressKey] = profile;
        }

        if (candidate.BaseId != 0)
        {
            profile.BaseIds.Add(candidate.BaseId);
        }

        profile.LastSeenUtc = DateTime.UtcNow;
        this.pluginLog?.Information(
            "Animus radar learned identity for {ObjectiveProgressKey}: baseId={BaseId}, name={Name}",
            state.ObjectiveProgressKey,
            candidate.BaseId,
            candidate.Name);
        return true;
    }

    private AnimusEnemyTargetCandidate? FindAnimusEnemyTarget(ActiveAnimusEnemyAutomationState state, Vector3 playerPosition)
    {
        var localPlayerId = this.objectTable.LocalPlayer?.GameObjectId ?? 0;
        var currentTargetAddress = this.targetManager.Target?.Address ?? IntPtr.Zero;
        var matchingTargets = new List<(IBattleChara Target, bool ExactIdentityMatch, float DistanceToPlayer, float DistanceToDestination)>();
        foreach (var candidate in this.objectTable.OfType<IBattleChara>())
        {
            if (candidate.Address == IntPtr.Zero
                || !candidate.IsTargetable
                || candidate.CurrentHp == 0
                || !IsBattleNpcObject(candidate)
                || !IsHostileBattleNpcObject(candidate)
                || this.IsKnownFriendlyBattleNpc(candidate))
            {
                continue;
            }

            var normalizedName = NormalizeAnimusAutomationText(candidate.Name.ToString());
            var exactNameMatch = string.Equals(normalizedName, state.NormalizedObjectiveName, StringComparison.Ordinal);
            var exactIdentityMatch = state.LearnedBaseIds.Contains(candidate.BaseId);
            if (!exactIdentityMatch && !exactNameMatch)
            {
                continue;
            }

            var distanceToPlayer = Vector3.Distance(playerPosition, candidate.Position);
            var distanceToDestination = state.SearchDestinations.Count == 0
                ? Vector2.Distance(candidate.Position.ToVector2(), state.Destination.ToVector2())
                : state.SearchDestinations.Min(destination => Vector2.Distance(candidate.Position.ToVector2(), destination.ToVector2()));
            var engagedWithPlayer = localPlayerId != 0 && (candidate.TargetObjectId == localPlayerId || candidate.CastTargetObjectId == localPlayerId);
            if (!exactIdentityMatch
                && !engagedWithPlayer
                && candidate.Address != currentTargetAddress
                && distanceToDestination > AnimusEnemySearchRadius
                && distanceToPlayer > AnimusEnemySearchRadius)
            {
                continue;
            }

            if (!exactIdentityMatch && this.TryRevalidateAnimusEnemyIdentity(state, candidate, exactNameMatch))
            {
                exactIdentityMatch = true;
            }

            if (!exactIdentityMatch && this.TryLearnAnimusEnemyIdentity(state, candidate, exactNameMatch))
            {
                exactIdentityMatch = true;
            }

            matchingTargets.Add((candidate, exactIdentityMatch, distanceToPlayer, distanceToDestination));
        }

        state.LastVisibleRadarMatchCount = matchingTargets.Count;
        state.LastExactRadarMatchCount = matchingTargets.Count(candidate => candidate.ExactIdentityMatch);

        if (matchingTargets.Count == 0)
        {
            return null;
        }

        AnimusEnemyTargetCandidate? best = null;
        foreach (var candidate in matchingTargets)
        {
            var nearbyMatchCount = matchingTargets.Count(other => Vector3.DistanceSquared(other.Target.Position, candidate.Target.Position) <= AnimusEnemyClusterRadius * AnimusEnemyClusterRadius);
            var hpRatio = candidate.Target.MaxHp > 0 ? (float)candidate.Target.CurrentHp / candidate.Target.MaxHp : 1f;
            var normalizedName = NormalizeAnimusAutomationText(candidate.Target.Name.ToString());
            var isExactName = string.Equals(normalizedName, state.NormalizedObjectiveName, StringComparison.Ordinal);
            var score = 100f;
            score += candidate.ExactIdentityMatch ? 70f : 0f;
            score += isExactName ? 40f : 0f;
            score += candidate.Target.Address == currentTargetAddress ? 18f : 0f;
            score += localPlayerId != 0 && (candidate.Target.TargetObjectId == localPlayerId || candidate.Target.CastTargetObjectId == localPlayerId) ? 22f : 0f;
            score += candidate.Target.IsCasting ? 8f : 0f;
            score += nearbyMatchCount >= NativeCombatAoeThreshold ? 6f : 0f;
            score += (1f - hpRatio) * 10f;
            score -= candidate.DistanceToPlayer * 2.2f;
            score -= candidate.DistanceToDestination * 0.35f;

            var resolved = new AnimusEnemyTargetCandidate(candidate.Target, score, nearbyMatchCount, candidate.DistanceToPlayer, candidate.DistanceToDestination, candidate.ExactIdentityMatch);
            if (best is null || resolved.Score > best.Value.Score)
            {
                best = resolved;
            }
        }

        return best;
    }

    private static bool DoesAnimusEnemyCandidateMatchObjective(IBattleChara candidate, string normalizedObjectiveName)
    {
        var normalizedCandidateName = NormalizeAnimusAutomationText(candidate.Name.ToString());
        if (string.IsNullOrEmpty(normalizedCandidateName) || string.IsNullOrEmpty(normalizedObjectiveName))
        {
            return false;
        }

        return string.Equals(normalizedCandidateName, normalizedObjectiveName, StringComparison.Ordinal);
    }

    private static string NormalizeAnimusAutomationText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString();
    }

    private NativeCombatActionChoice? ResolveAnimusEnemyActionChoice(NativeCombatProfile profile, IBattleChara target, int nearbyMatchCount, float distanceToTarget)
    {
        if (profile.PullActions.Length > 0
            && (!this.condition[ConditionFlag.InCombat]
                || distanceToTarget > profile.PreferredRange + 1.5f && distanceToTarget <= profile.PullRange + 1.5f))
        {
            foreach (var actionId in profile.PullActions)
            {
                if (this.CanUseNativeCombatAction(actionId, target.GameObjectId))
                {
                    return new NativeCombatActionChoice(actionId, this.GetNativeCombatActionLabel(actionId), profile.PullRange, IsArea: false, IsPull: true);
                }
            }
        }

        if (nearbyMatchCount >= NativeCombatAoeThreshold)
        {
            foreach (var actionId in profile.AreaActions)
            {
                if (this.CanUseNativeCombatAction(actionId, target.GameObjectId))
                {
                    return new NativeCombatActionChoice(actionId, this.GetNativeCombatActionLabel(actionId), profile.AreaRange, IsArea: true, IsPull: false);
                }
            }
        }

        foreach (var actionId in profile.SingleTargetActions)
        {
            if (this.CanUseNativeCombatAction(actionId, target.GameObjectId))
            {
                return new NativeCombatActionChoice(actionId, this.GetNativeCombatActionLabel(actionId), profile.PreferredRange, IsArea: false, IsPull: false);
            }
        }

        foreach (var actionId in profile.PullActions)
        {
            if (this.CanUseNativeCombatAction(actionId, target.GameObjectId))
            {
                return new NativeCombatActionChoice(actionId, this.GetNativeCombatActionLabel(actionId), profile.PullRange, IsArea: false, IsPull: true);
            }
        }

        return null;
    }

    private bool TryMoveToAnimusEnemyTarget(ActiveAnimusEnemyAutomationState state, Vector3 playerPosition, Vector3 targetPosition, float desiredRange)
    {
        if (this.movementIpc.IsPathRunning() || this.movementIpc.IsSimpleMovePathfindInProgress())
        {
            state.MoveActive = true;
            return true;
        }

        if ((DateTime.UtcNow - state.LastMoveAttemptUtc).TotalSeconds < AnimusEnemyMoveRetrySeconds)
        {
            return state.MoveActive;
        }

        var approachPoint = this.ResolveNativeCombatApproachPoint(playerPosition, targetPosition, desiredRange);
        state.LastMoveAttemptUtc = DateTime.UtcNow;
        if (!this.movementIpc.PathfindAndMoveTo(approachPoint, flying: false))
        {
            state.MoveActive = false;
            return false;
        }

        state.MoveActive = true;
        return true;
    }
}