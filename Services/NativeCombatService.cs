using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using iFate.Windows;
using iFate.Services.Combat;

namespace iFate.Services;


internal sealed class NativeCombatService
{
    internal readonly MainWindow mainWindow;

    public NativeCombatService(ServiceContainer services)
    {
        this.mainWindow = services.GetRequiredService<MainWindow>();
    }

    private CombatBackendPolicyService combatBackendPolicy => this.mainWindow.combatBackendPolicy;
    private Dalamud.Plugin.Services.IObjectTable objectTable => this.mainWindow.objectTable;
    private Dalamud.Plugin.Services.IDataManager dataManager => this.mainWindow.dataManager;
    private Combat.Backends.NativeCombatStartHandler nativeCombatStart => this.mainWindow.nativeCombatStart;
    private FateInteractionState? activeFateInteraction => this.mainWindow.activeFateInteraction;

    private bool TryBeginBackendActivation(
        FateInteractionState interaction,
        string engineName,
        bool hasLiveFate,
        bool selectedForEncounter,
        bool backendAlreadyActive,
        bool anotherBackendActive,
        DateTime lastAttemptUtc,
        double retrySeconds,
        bool preferNpcInteraction,
        Action<DateTime> recordAttemptUtc,
        Action<FateInteractionState, string, bool> logStatus,
        string backendNotSelectedMessage)
        => this.mainWindow.TryBeginBackendActivation(interaction, engineName, hasLiveFate, selectedForEncounter, backendAlreadyActive, anotherBackendActive, lastAttemptUtc, retrySeconds, preferNpcInteraction, recordAttemptUtc, logStatus, backendNotSelectedMessage);

    private bool TryStartBackendActivation(
        Func<bool> isBackendAvailable,
        Action<string, bool> logStatus,
        string unavailableMessage,
        Func<bool> activateBackend,
        string activationFailureMessage)
        => this.mainWindow.TryStartBackendActivation(isBackendAvailable, logStatus, unavailableMessage, activateBackend, activationFailureMessage);

    private void AppendCombatBackendTelemetry(FateInteractionState interaction, string backend, string phase, bool success, string? detail = null)
        => this.mainWindow.AppendCombatBackendTelemetry(interaction, backend, phase, success, detail);

    private void AppendCombatBackendStopTelemetry(FateInteractionState interaction, string backend, DateTime activatedUtc, bool clearInteraction, string? detail)
        => this.mainWindow.AppendCombatBackendStopTelemetry(interaction, backend, activatedUtc, clearInteraction, detail);

    private void ApplyNativeBackendStartState(FateInteractionState interaction, string movementContext, Action<CombatBackendStartTimes> applyState)
        => this.mainWindow.ApplyNativeBackendStartState(interaction, movementContext, applyState);

    private void PublishBackendActivationStatus(string routeMessage, string logTemplate, params object[] args)
        => this.mainWindow.PublishBackendActivationStatus(routeMessage, logTemplate, args);

    private bool TryHandleFateYesNoPrompt(Vector3 playerPosition)
        => this.mainWindow.TryHandleFateYesNoPrompt(playerPosition);

    private bool TryHandleFateSelectStringPrompt(Vector3 playerPosition)
        => this.mainWindow.TryHandleFateSelectStringPrompt(playerPosition);

    private bool TryHandleFateSelectIconStringPrompt(Vector3 playerPosition)
        => this.mainWindow.TryHandleFateSelectIconStringPrompt(playerPosition);

    private bool TryHandleFateTalkPrompt(Vector3 playerPosition)
        => this.mainWindow.TryHandleFateTalkPrompt(playerPosition);

    private bool IsAnyFateDialogOpen()
        => this.mainWindow.IsAnyFateDialogOpen();

    private void ResetSharedCombatMobility(FateInteractionState interaction, bool stopMovement)
        => this.mainWindow.ResetSharedCombatMobility(interaction, stopMovement);

    private MainWindow.CombatRadarSnapshot BuildCombatRadarSnapshot(FateInteractionState interaction, IFate liveFate, Vector3 playerPosition)
        => this.mainWindow.BuildCombatRadarSnapshot(interaction, liveFate, playerPosition);

    private bool IsCombatMovementPathActive()
        => this.mainWindow.IsCombatMovementPathActive();

    private void ProcessSharedCombatMobility(FateInteractionState interaction, IFate liveFate, CombatEngineKind sourceEngine, float desiredRange, MainWindow.CombatRadarSnapshot? radar = null)
        => this.mainWindow.ProcessSharedCombatMobility(interaction, liveFate, sourceEngine, desiredRange, radar);

    private Vector3 ResolveCombatRadarApproachAnchor(FateInteractionState interaction, MainWindow.CombatRadarSnapshot radar, float desiredRange)
        => this.mainWindow.ResolveCombatRadarApproachAnchor(interaction, radar, desiredRange);

    private void FinalizeCombatLearningAttempt(FateInteractionState interaction, bool completed, DateTime timestampUtc)
        => this.mainWindow.FinalizeCombatLearningAttempt(interaction, completed, timestampUtc);

    private void ReleaseActiveFateInteractionReference(FateInteractionState interaction)
        => this.mainWindow.ReleaseActiveFateInteractionReference(interaction);

    private void SetRouteActionStatus(string message, Vector4 color)
        => this.mainWindow.SetRouteActionStatus(message, color);

    private string BuildSharedCombatMobilityDetailSuffix(FateInteractionState interaction)
        => this.mainWindow.BuildSharedCombatMobilityDetailSuffix(interaction);

    private MainWindow.CombatRadarCluster? FindCombatRadarCluster(MainWindow.CombatRadarSnapshot radar, IBattleChara target)
        => this.mainWindow.FindCombatRadarCluster(radar, target);

    private float ScoreCombatRadarContact(FateInteractionState interaction, MainWindow.CombatRadarContact contact, int clusterSize, float clusterScore)
        => this.mainWindow.ScoreCombatRadarContact(interaction, contact, clusterSize, clusterScore);

    private bool ShouldUseTankCombatRoundup(FateInteractionState interaction, int clusterSize)
        => this.mainWindow.ShouldUseTankCombatRoundup(interaction, clusterSize);

    private bool HasCombatMovementDestinationChanged(Vector3 previousDestination, Vector3 nextDestination, float refreshDistance)
        => this.mainWindow.HasCombatMovementDestinationChanged(previousDestination, nextDestination, refreshDistance);

    private bool TryLogCombatStatus(DateTime lastStatusUtc, double throttleSeconds, string message, bool warning)
        => this.mainWindow.TryLogCombatStatus(lastStatusUtc, throttleSeconds, message, warning);

    internal const double NativeCombatRetrySeconds = 1d;
    internal const double NativeCombatReleaseDelaySeconds = 10d;
    internal const double NativeCombatStatusIntervalSeconds = 5d;
    internal const double NativeCombatRetargetCooldownSeconds = 0.2d;
    internal const double NativeCombatActionRetrySeconds = 0.2d;
    internal const double NativeCombatMoveRetrySeconds = 1.25d;
    internal const float NativeCombatPathRefreshDistance = 3f;
    internal const float NativeCombatAoeAnchorRadius = 5f;
    internal const int NativeCombatAoeThreshold = 3;
    internal const float NativeCombatApproachVerticalRadius = 10f;
    internal const float NativeCombatApproachHorizontalRadius = 4f;
    internal const float NativeCombatMeleeRange = 3.2f;
    internal const float NativeCombatMeleeAoeRange = 5.5f;
    internal const float NativeCombatRangedRange = 24.5f;
    internal const float NativeCombatRangedAoeRange = 12f;
    internal const float NativeCombatCloseCasterAoeRange = 6f;

    internal static readonly IReadOnlyDictionary<uint, NativeCombatProfile> NativeCombatProfiles = CreateNativeCombatProfiles();

    internal sealed record NativeCombatProfile(
        string Label,
        uint[] SingleTargetActions,
        uint[] AreaActions,
        uint[] PullActions,
        float PreferredRange,
        float AreaRange,
        float PullRange);

    internal readonly record struct NativeCombatTargetCandidate(
        IBattleChara Target,
        float Score,
        int NearbyClusterSize,
        float DistanceToPlayer,
        float DistanceToFateCenter,
        float HealthRatio);

    internal readonly record struct NativeCombatActionChoice(
        uint ActionId,
        string Label,
        float Range,
        bool IsArea,
        bool IsPull);





    internal bool ShouldUseNativeCombatEngine(FateInteractionState interaction, bool allowOverride = false)
        => this.combatBackendPolicy.ShouldUseBackend(
            this.mainWindow.configuration.CombatEngine,
            CombatBackendKind.InternalTactical,
            interaction.Behavior,
            allowOverride);

    internal NativeCombatProfile? GetCurrentNativeCombatProfile()
    {
        var jobId = this.objectTable.LocalPlayer?.ClassJob.RowId ?? 0;
        return jobId != 0 && NativeCombatProfiles.TryGetValue(jobId, out var profile)
            ? profile
            : null;
    }

    internal bool TryActivateNativeCombat(FateInteractionState interaction, IFate? liveFate, bool preferNpcInteraction, bool allowOverride = false)
    {
        if (!this.TryBeginBackendActivation(
            interaction,
            engineName: "iFate Internal",
            hasLiveFate: liveFate is not null,
            selectedForEncounter: this.ShouldUseNativeCombatEngine(interaction, allowOverride),
            backendAlreadyActive: interaction.NativeCombatActive,
            anotherBackendActive: interaction.BossModCombatActive || interaction.WrathComboCombatActive || interaction.RotationSolverCombatActive,
            lastAttemptUtc: interaction.LastNativeCombatHandoffAttemptUtc,
            retrySeconds: NativeCombatRetrySeconds,
            preferNpcInteraction: preferNpcInteraction,
            recordAttemptUtc: now => interaction.LastNativeCombatHandoffAttemptUtc = now,
            logStatus: this.LogNativeCombatStatus,
            backendNotSelectedMessage: $"iFate Internal is not selected for {interaction.FateName}; skipping internal combat activation."))
        {
            return false;
        }
        return this.TryStartBackendActivation(
            isBackendAvailable: () => this.GetCurrentNativeCombatProfile() is not null,
            logStatus: (message, warn) => this.LogNativeCombatStatus(interaction, message, warn),
            unavailableMessage: "iFate Internal has no supported action profile for the current job yet.",
            activateBackend: () => this.TryStartNativeCombatSession(interaction, liveFate),
            activationFailureMessage: $"iFate Internal failed to activate for {interaction.FateName}; combat handoff is waiting.");
    }

    internal bool TryStartNativeCombatSession(FateInteractionState interaction, IFate? liveFate)
    {
        var startResult = this.nativeCombatStart.TryStart();
        if (!startResult.Started)
        {
            this.AppendCombatBackendTelemetry(interaction, "Internal", "Start", success: false, detail: startResult.FailureMessage);
            return false;
        }

        this.ApplyNativeBackendStartState(
            interaction,
            movementContext: "MainWindow.NativeCombat (Activate)",
            applyState: startTimes =>
            {
                interaction.NativeCombatActive = true;
                interaction.NativeCombatActivatedUtc = startTimes.ActivatedUtc;
                interaction.LastNativeCombatLiveFateUtc = startTimes.LastLiveFateUtc;
                interaction.LastNativeCombatStatusUtc = DateTime.MinValue;
                interaction.NativeCombatTargetAddress = IntPtr.Zero;
                interaction.NativeCombatTargetName = string.Empty;
                interaction.NativeCombatLastActionLabel = string.Empty;
                interaction.NativeCombatLastActionId = 0;
                interaction.NativeCombatLastNearbyClusterSize = 0;
                interaction.NativeCombatLastTargetScore = 0f;
            });

        this.PublishBackendActivationStatus(
            $"iFate Internal is handling combat for {interaction.FateName} via {startResult.ProfileLabel}.",
            "iFate Internal handoff armed for {FateName}; profile={Profile}",
            interaction.FateName,
            startResult.ProfileLabel);
        this.AppendCombatBackendTelemetry(interaction, "Internal", "Start", success: true);
        return true;
    }

    internal void ProcessNativeCombatSession(FateInteractionState interaction, IFate? liveFate)
    {
        if (!interaction.NativeCombatActive)
        {
            return;
        }

        if (!this.combatBackendPolicy.ShouldMaintainBackend(
            this.mainWindow.configuration.CombatEngine,
            CombatBackendKind.InternalTactical,
            interaction.SuppressBossModForCurrentEncounter))
        {
            this.StopNativeCombatSession(interaction, "iFate Internal combat handoff released.", clearInteraction: false);
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        var profile = this.GetCurrentNativeCombatProfile();
        if (localPlayer is null || profile is null)
        {
            this.StopNativeCombatSession(interaction, "iFate Internal lost its local player or job profile; combat handoff released.", clearInteraction: false);
            return;
        }

        if (this.mainWindow.configuration.AutoAcceptFateDialogs && liveFate is not null)
        {
            _ = this.TryHandleFateYesNoPrompt(localPlayer.Position)
                || this.TryHandleFateSelectStringPrompt(localPlayer.Position)
                || this.TryHandleFateSelectIconStringPrompt(localPlayer.Position)
                || this.TryHandleFateTalkPrompt(localPlayer.Position);
        }

        if (liveFate is not null)
        {
            interaction.LastNativeCombatLiveFateUtc = DateTime.UtcNow;
        }
        else if (!this.mainWindow.condition[ConditionFlag.InCombat]
            && !this.IsAnyFateDialogOpen()
            && interaction.LastNativeCombatLiveFateUtc != DateTime.MinValue
            && (DateTime.UtcNow - interaction.LastNativeCombatLiveFateUtc).TotalSeconds >= NativeCombatReleaseDelaySeconds)
        {
            this.StopNativeCombatSession(interaction, $"iFate Internal cleared combat for {interaction.FateName}; the FATE is no longer active.", clearInteraction: true);
            return;
        }

        if (liveFate is null)
        {
            this.ResetSharedCombatMobility(interaction, stopMovement: true);
            this.LogNativeCombatStatus(interaction, $"iFate Internal is waiting for {interaction.FateName}; no live FATE object is available.", warning: false);
            return;
        }

        var radar = this.BuildCombatRadarSnapshot(interaction, liveFate, localPlayer.Position);
        interaction.CombatRadarSummary = radar.Summary;

        if (radar.Focus is not { } focus)
        {
            this.ResetSharedCombatMobility(interaction, stopMovement: true);
            interaction.NativeCombatMoveActive = false;
            this.LogNativeCombatStatus(interaction, $"iFate Internal is waiting for a live battle target at {interaction.FateName}.", warning: false);
            return;
        }

        interaction.NativeCombatTargetAddress = focus.Target.Address;
        interaction.NativeCombatTargetName = focus.Target.Name.ToString();
        interaction.NativeCombatLastNearbyClusterSize = focus.ClusterSize;
        interaction.NativeCombatLastTargetScore = focus.Score;

        if ((DateTime.UtcNow - interaction.LastNativeCombatRetargetUtc).TotalSeconds >= NativeCombatRetargetCooldownSeconds)
        {
            _ = this.TrySetNativeCombatTarget(focus.Target);
            interaction.LastNativeCombatRetargetUtc = DateTime.UtcNow;
        }

        var holdingForCombatStart = interaction.LearnedOnlyAttackInCombat && !this.mainWindow.condition[ConditionFlag.InCombat];
        // Disabled: Always attack on FATE arrival, regardless of adaptive learning.
        // if (holdingForCombatStart)
        // {
        //     this.ResetSharedCombatMobility(interaction, stopMovement: true);
        //     interaction.NativeCombatMoveActive = false;
        //     this.LogNativeCombatStatus(interaction, $"iFate Internal is holding fire at {interaction.FateName} until combat starts.", warning: false);
        //     return;
        // }

        var actionChoice = this.ResolveNativeCombatActionChoice(interaction, profile, focus.Target, focus.ClusterSize, focus.DistanceToPlayer);
        var desiredRange = ResolveNativeCombatDesiredRange(profile, actionChoice);
        if (this.mainWindow.configuration.EnableCombatMobility)
        {
            this.ProcessSharedCombatMobility(interaction, liveFate, CombatEngineKind.InternalTactical, desiredRange, radar);
            interaction.NativeCombatMoveActive = interaction.CombatMobilityMoveActive;
        }
        else
        {
            this.ResetSharedCombatMobility(interaction, stopMovement: false);
        }

        if (this.mainWindow.condition[ConditionFlag.Casting])
        {
            if (this.IsCombatMovementPathActive())
            {
                this.mainWindow.MovementAutomation.EnsureStopMovement("MainWindow.NativeCombat (Casting)");
            }

            interaction.NativeCombatMoveActive = false;
            interaction.NativeCombatMoveDestination = Vector3.Zero;
            this.ResetSharedCombatMobility(interaction, stopMovement: false);
            return;
        }

        if (actionChoice is null)
        {
            this.LogNativeCombatStatus(interaction, $"iFate Internal has no ready GCD for {interaction.FateName} on the current job profile.", warning: false);
            return;
        }

        if (interaction.CombatMobilityMoveActive)
        {
            return;
        }

        var approachAnchorPosition = this.ResolveCombatRadarApproachAnchor(interaction, radar, desiredRange);
        var inRange = this.IsTargetWithinNativeCombatRange(localPlayer.Position, approachAnchorPosition, desiredRange);
        if (inRange)
        {
            if (this.IsCombatMovementPathActive())
            {
                this.mainWindow.MovementAutomation.EnsureStopMovement("MainWindow.NativeCombat (InRange)");
            }

            interaction.NativeCombatMoveActive = false;
            interaction.NativeCombatMoveDestination = Vector3.Zero;
            // Ensure movement is fully stopped before attempting an action to reduce action-fail races
            this.mainWindow.MovementAutomation.EnsureStopMovement("MainWindow.NativeCombat (InRange) (ensured)");
            if ((DateTime.UtcNow - interaction.LastNativeCombatActionAttemptUtc).TotalSeconds >= NativeCombatActionRetrySeconds
                && this.TryUseNativeCombatAction(actionChoice.Value.ActionId, focus.Target.GameObjectId))
            {
                interaction.LastNativeCombatActionAttemptUtc = DateTime.UtcNow;
                interaction.NativeCombatLastActionId = actionChoice.Value.ActionId;
                interaction.NativeCombatLastActionLabel = actionChoice.Value.Label;
            }
        }
        else
        {
            _ = this.TryMoveToNativeCombatTarget(interaction, localPlayer.Position, approachAnchorPosition, desiredRange);
        }

        if ((DateTime.UtcNow - interaction.LastNativeCombatStatusUtc).TotalSeconds >= NativeCombatStatusIntervalSeconds)
        {
            interaction.LastNativeCombatStatusUtc = DateTime.UtcNow;
            this.mainWindow.pluginLog?.Information(this.BuildNativeCombatDetail(interaction));
        }
    }

    internal void StopNativeCombatSession(FateInteractionState interaction, string? statusMessage, bool clearInteraction)
    {
        if (!interaction.NativeCombatActive)
        {
            if (clearInteraction && ReferenceEquals(this.activeFateInteraction, interaction))
            {
                this.FinalizeCombatLearningAttempt(interaction, completed: false, DateTime.UtcNow);
                this.ReleaseActiveFateInteractionReference(interaction);
            }

            return;
        }
        var activatedUtc = interaction.NativeCombatActivatedUtc;

        if (interaction.NativeCombatMoveActive || this.mainWindow.MovementAutomation.movementIpc.IsPathRunning() || this.mainWindow.MovementAutomation.movementIpc.IsSimpleMovePathfindInProgress())
        {
            this.mainWindow.MovementAutomation.EnsureStopMovement("MainWindow.NativeCombat (StopNativeCombatSession)");
        }

        interaction.NativeCombatActive = false;
        interaction.NativeCombatMoveActive = false;
        interaction.NativeCombatActivatedUtc = DateTime.MinValue;
        interaction.LastNativeCombatStatusUtc = DateTime.MinValue;
        interaction.LastNativeCombatLiveFateUtc = DateTime.MinValue;
        interaction.LastNativeCombatRetargetUtc = DateTime.MinValue;
        interaction.LastNativeCombatActionAttemptUtc = DateTime.MinValue;
        interaction.LastNativeCombatMoveAttemptUtc = DateTime.MinValue;
        interaction.NativeCombatTargetAddress = IntPtr.Zero;
        interaction.NativeCombatTargetName = string.Empty;
        interaction.NativeCombatLastActionLabel = string.Empty;
        interaction.NativeCombatLastActionId = 0;
        interaction.NativeCombatLastNearbyClusterSize = 0;
        interaction.NativeCombatLastTargetScore = 0f;
        interaction.NativeCombatMoveDestination = Vector3.Zero;
        this.ResetSharedCombatMobility(interaction, stopMovement: true);
        this.AppendCombatBackendStopTelemetry(interaction, "Internal", activatedUtc, clearInteraction, statusMessage);

        if (!string.IsNullOrWhiteSpace(statusMessage))
        {
            this.SetRouteActionStatus(statusMessage, new Vector4(0.84f, 0.76f, 0.50f, 1f));
            this.mainWindow.pluginLog?.Information(statusMessage);
        }

        if (clearInteraction && ReferenceEquals(this.activeFateInteraction, interaction))
        {
            this.FinalizeCombatLearningAttempt(interaction, completed: false, DateTime.UtcNow);
            this.ReleaseActiveFateInteractionReference(interaction);
        }
    }

    internal string BuildNativeCombatDetail(FateInteractionState interaction)
    {
        var targetSummary = string.IsNullOrWhiteSpace(interaction.NativeCombatTargetName)
            ? "No target locked yet."
            : $"Focusing {interaction.NativeCombatTargetName} from a pack of {interaction.NativeCombatLastNearbyClusterSize} (score {interaction.NativeCombatLastTargetScore:0.0}).";
        var actionSummary = interaction.NativeCombatLastActionId == 0
            ? "No GCD has fired yet."
            : $"Last action: {interaction.NativeCombatLastActionLabel}.";
        var learningSuffix = string.IsNullOrWhiteSpace(interaction.LearnedCombatLabel)
            ? string.Empty
            : $" Read so far: {interaction.LearnedCombatLabel}. {interaction.LearnedCombatDetail}";
        return $"iFate is handling {interaction.FateName} directly. {targetSummary} {actionSummary}{learningSuffix}{this.BuildSharedCombatMobilityDetailSuffix(interaction)}";
    }

    internal IEnumerable<NativeCombatTargetCandidate> BuildNativeCombatTargetCandidates(FateInteractionState interaction, IFate liveFate, Vector3 playerPosition, MainWindow.CombatRadarSnapshot? radar = null)
    {
        radar ??= this.BuildCombatRadarSnapshot(interaction, liveFate, playerPosition);
        foreach (var contact in radar.Contacts)
        {
            var cluster = this.FindCombatRadarCluster(radar, contact.Target);
            var nearbyClusterSize = cluster?.Contacts.Count ?? 1;
            var score = this.ScoreCombatRadarContact(interaction, contact, nearbyClusterSize, cluster?.Score ?? 0f);
            yield return new NativeCombatTargetCandidate(contact.Target, score, nearbyClusterSize, contact.DistanceToPlayer, contact.DistanceToFateCenter, contact.HealthRatio);
        }
    }

    private NativeCombatActionChoice? ResolveNativeCombatActionChoice(FateInteractionState interaction, NativeCombatProfile profile, IBattleChara target, int nearbyClusterSize, float distanceToTarget)
    {
        var inCombat = this.mainWindow.condition[ConditionFlag.InCombat];
        var canOpen = inCombat || !interaction.LearnedOnlyAttackInCombat;
        if (!canOpen)
        {
            return null;
        }

        if (this.ShouldPreferNativePullAction(interaction, profile, distanceToTarget))
        {
            foreach (var actionId in profile.PullActions)
            {
                if (this.CanUseNativeCombatAction(actionId, target.GameObjectId))
                {
                    return new NativeCombatActionChoice(actionId, this.GetNativeCombatActionLabel(actionId), profile.PullRange, IsArea: false, IsPull: true);
                }
            }
        }

        if (nearbyClusterSize >= this.ResolveNativeCombatAreaThreshold(interaction))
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

    internal static float ResolveNativeCombatDesiredRange(NativeCombatProfile profile, NativeCombatActionChoice? actionChoice)
    {
        if (actionChoice is not { } selectedAction)
        {
            return profile.PreferredRange;
        }

        return selectedAction.IsPull && IsNativeCombatMeleeProfile(profile)
            ? profile.PreferredRange
            : selectedAction.Range;
    }

    internal static bool IsNativeCombatMeleeProfile(NativeCombatProfile profile)
        => profile.PreferredRange <= NativeCombatMeleeRange + 0.5f;

    internal int ResolveNativeCombatAreaThreshold(FateInteractionState interaction)
    {
        var threshold = string.Equals(interaction.LearnedCombatLabel, "Swarm control", StringComparison.OrdinalIgnoreCase)
            || interaction.LearningPeakNearbyHostiles >= MainWindow.CombatLearningSwarmHostileThreshold
                ? Math.Max(2, NativeCombatAoeThreshold - 1)
                : NativeCombatAoeThreshold;

        return this.ShouldUseTankCombatRoundup(interaction, clusterSize: 2)
            ? Math.Min(2, threshold)
            : threshold;
    }

    internal bool ShouldPreferNativePullAction(FateInteractionState interaction, NativeCombatProfile profile, float distanceToTarget)
    {
        if (profile.PullActions.Length == 0)
        {
            return false;
        }

        if (!this.mainWindow.condition[ConditionFlag.InCombat])
        {
            return !interaction.LearnedOnlyAttackInCombat;
        }

        return distanceToTarget > profile.PreferredRange + 1.5f
            && distanceToTarget <= profile.PullRange + 1.5f;
    }

    internal bool TryMoveToNativeCombatTarget(FateInteractionState interaction, Vector3 playerPosition, Vector3 targetPosition, float desiredRange)
    {
        var approachPoint = this.ResolveNativeCombatApproachPoint(playerPosition, targetPosition, desiredRange);
        if (this.IsCombatMovementPathActive())
        {
            if (!this.HasCombatMovementDestinationChanged(interaction.NativeCombatMoveDestination, approachPoint, NativeCombatPathRefreshDistance))
            {
                interaction.NativeCombatMoveActive = true;
                return true;
            }

            this.mainWindow.MovementAutomation.EnsureStopMovement("MainWindow.NativeCombat (TryMoveToNativeCombatTarget)");
            interaction.LastNativeCombatMoveAttemptUtc = DateTime.MinValue;
            interaction.NativeCombatMoveActive = false;
            interaction.NativeCombatMoveDestination = Vector3.Zero;
        }

        if ((DateTime.UtcNow - interaction.LastNativeCombatMoveAttemptUtc).TotalSeconds < NativeCombatMoveRetrySeconds)
        {
            return interaction.NativeCombatMoveActive;
        }

        interaction.LastNativeCombatMoveAttemptUtc = DateTime.UtcNow;
        if (!this.mainWindow.MovementAutomation.movementIpc.PathfindAndMoveTo(approachPoint, flying: false))
        {
            interaction.NativeCombatMoveActive = false;
            interaction.NativeCombatMoveDestination = Vector3.Zero;
            this.LogNativeCombatStatus(interaction, $"iFate Internal could not start a combat path for {interaction.FateName}.", warning: true);
            return false;
        }

        interaction.NativeCombatMoveActive = true;
        interaction.NativeCombatMoveDestination = approachPoint;
        return true;
    }

    internal Vector3 ResolveNativeCombatApproachPoint(Vector3 playerPosition, Vector3 targetPosition, float desiredRange)
    {
        var offset = targetPosition - playerPosition;
        var horizontalOffset = new Vector2(offset.X, offset.Z);
        if (horizontalOffset.LengthSquared() <= 0.01f)
        {
            return this.mainWindow.MovementAutomation.movementIpc.PointOnFloor(targetPosition, allowUnlandable: false, verticalSearch: NativeCombatApproachVerticalRadius)
                ?? this.mainWindow.MovementAutomation.movementIpc.NearestPoint(targetPosition, NativeCombatApproachHorizontalRadius, NativeCombatApproachVerticalRadius)
                ?? targetPosition;
        }

        var direction = Vector2.Normalize(horizontalOffset);
        var rawApproach = new Vector3(
            targetPosition.X - (direction.X * MathF.Max(1.5f, desiredRange - 0.75f)),
            targetPosition.Y,
            targetPosition.Z - (direction.Y * MathF.Max(1.5f, desiredRange - 0.75f)));
        return this.mainWindow.MovementAutomation.movementIpc.PointOnFloor(rawApproach, allowUnlandable: false, verticalSearch: NativeCombatApproachVerticalRadius)
            ?? this.mainWindow.MovementAutomation.movementIpc.NearestPoint(rawApproach, NativeCombatApproachHorizontalRadius, NativeCombatApproachVerticalRadius)
            ?? rawApproach;
    }

    internal bool IsTargetWithinNativeCombatRange(Vector3 playerPosition, Vector3 targetPosition, float desiredRange)
        => Vector3.Distance(playerPosition, targetPosition) <= desiredRange + 1.5f;

    internal unsafe bool TrySetNativeCombatTarget(IBattleChara target)
    {
        if (target.Address == IntPtr.Zero || this.mainWindow.targetManager.Target?.Address == target.Address)
        {
            return true;
        }

        var targetSystem = TargetSystem.Instance();
        if (targetSystem is null)
        {
            return false;
        }

        targetSystem->Target = (GameObject*)target.Address;
        return true;
    }

    internal bool CanUseNativeCombatAction(uint actionId, ulong targetId)
    {
        return ClientInterop.IsActionReady(ActionType.Action, actionId, targetId);
    }

    internal bool TryUseNativeCombatAction(uint actionId, ulong targetId)
    {
        return ClientInterop.IsActionReady(ActionType.Action, actionId, targetId)
            && ClientInterop.UseAction(ActionType.Action, actionId, targetId);
    }

    internal string GetNativeCombatActionLabel(uint actionId)
    {
        var row = this.dataManager.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRowOrDefault(actionId);
        var name = row?.Name.ToString();
        return string.IsNullOrWhiteSpace(name)
            ? $"Action {actionId}"
            : $"{name} ({actionId})";
    }

    internal void LogNativeCombatStatus(FateInteractionState interaction, string message, bool warning)
    {
        if (!this.TryLogCombatStatus(interaction.LastNativeCombatStatusUtc, NativeCombatStatusIntervalSeconds, message, warning))
        {
            return;
        }

        interaction.LastNativeCombatStatusUtc = DateTime.UtcNow;
    }

    internal static IReadOnlyDictionary<uint, NativeCombatProfile> CreateNativeCombatProfiles()
    {
        var profiles = new Dictionary<uint, NativeCombatProfile>();

        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Paladin / Gladiator", [9], [7381], [24], NativeCombatMeleeRange, NativeCombatMeleeAoeRange, 20f), 1u, 19u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Warrior / Marauder", [31], [41], [46], NativeCombatMeleeRange, NativeCombatMeleeAoeRange, 20f), 3u, 21u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Dark Knight", [3617], [3621], [3624], NativeCombatMeleeRange, NativeCombatMeleeAoeRange, 20f), 32u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Gunbreaker", [16137], [16141], [16143], NativeCombatMeleeRange, NativeCombatMeleeAoeRange, 20f), 37u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Monk / Pugilist", [53], [62], [], NativeCombatMeleeRange, NativeCombatMeleeAoeRange, NativeCombatMeleeRange), 2u, 20u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Dragoon / Lancer", [75], [86], [90], NativeCombatMeleeRange, NativeCombatMeleeAoeRange, 15f), 4u, 22u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Ninja / Rogue", [2240], [2254], [2247], NativeCombatMeleeRange, NativeCombatMeleeAoeRange, 15f), 29u, 30u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Samurai", [7477], [7483], [], NativeCombatMeleeRange, NativeCombatMeleeAoeRange, NativeCombatMeleeRange), 34u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Reaper", [24373], [24376], [24386], NativeCombatMeleeRange, NativeCombatMeleeAoeRange, 15f), 39u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Bard / Archer", [16495, 97], [25783, 106], [16495, 97], NativeCombatRangedRange, NativeCombatRangedAoeRange, NativeCombatRangedRange), 5u, 23u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Machinist", [7411, 2866], [25786, 2870], [7411, 2866], NativeCombatRangedRange, NativeCombatRangedAoeRange, NativeCombatRangedRange), 31u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Dancer", [15989], [15993], [15989], NativeCombatRangedRange, NativeCombatCloseCasterAoeRange, NativeCombatRangedRange), 38u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("White Mage / Conjurer", [16533, 3568, 119], [139], [16533, 3568, 119], NativeCombatRangedRange, NativeCombatCloseCasterAoeRange, NativeCombatRangedRange), 6u, 24u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Scholar", [16540, 3584, 163], [16539], [16540, 3584, 163], NativeCombatRangedRange, NativeCombatCloseCasterAoeRange, NativeCombatRangedRange), 28u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Summoner", [3579, 163], [16511], [3579, 163], NativeCombatRangedRange, NativeCombatRangedAoeRange, NativeCombatRangedRange), 27u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Arcanist", [163], [16511], [163], NativeCombatRangedRange, NativeCombatRangedAoeRange, NativeCombatRangedRange), 26u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Astrologian", [3596], [3615], [3596], NativeCombatRangedRange, NativeCombatRangedRange, NativeCombatRangedRange), 33u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Black Mage / Thaumaturge", [141, 142], [147, 141, 142], [141, 142], NativeCombatRangedRange, NativeCombatRangedRange, NativeCombatRangedRange), 7u, 25u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Red Mage", [7503], [7509], [7503], NativeCombatRangedRange, NativeCombatRangedRange, NativeCombatRangedRange), 35u);
        AddNativeCombatProfiles(profiles, new NativeCombatProfile("Sage", [24283], [24285], [24283], NativeCombatRangedRange, NativeCombatCloseCasterAoeRange, NativeCombatRangedRange), 40u);

        return profiles;
    }

    internal static void AddNativeCombatProfiles(Dictionary<uint, NativeCombatProfile> profiles, NativeCombatProfile profile, params uint[] jobIds)
    {
        foreach (var jobId in jobIds)
        {
            profiles[jobId] = profile;
        }
    }
}
