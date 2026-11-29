using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using static iFate.Windows.FateDisplayHelpers;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private static readonly TimeSpan FateCacheRefreshInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PendingCompletionProcessInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ContinuousAutomationInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan UiHitchReportCooldown = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan FateProgressRegressionHoldDuration = TimeSpan.FromMilliseconds(1250);
    private static readonly TimeSpan StartupRuntimeResumeDelay = TimeSpan.FromMilliseconds(2500);
    private const double UiFrameHitchThresholdMs = 100d;
    private const double UiPhaseHotThresholdMs = 25d;

    private readonly List<FateViewModel> cachedAllFates = [];
    private DateTime lastFullFateRefreshUtc = DateTime.MinValue;
    private uint lastFullFateRefreshTerritory;
    private uint lastFullFateRefreshInstance = uint.MaxValue;
    private bool runtimeLogoutHandled;
    private DateTime lastUiHitchReportUtc = DateTime.MinValue;
    private DateTime lastPendingCompletionProcessUtc = DateTime.MinValue;
    private DateTime lastContinuousAutomationMaintainUtc = DateTime.MinValue;
    private DateTime lastGemstoneCapCheckUtc = DateTime.MinValue;

    private readonly record struct UiPhaseTiming(string Name, double Milliseconds);

    private sealed record FateProgressRegressionHold(float LiveProgress, DateTime FirstSeenUtc);

    private bool ShouldRebuildFateCache(uint territory)
    {
        return FateRuntimePolicy.RefreshDue(this.lastFullFateRefreshUtc, this.lastFullFateRefreshTerritory,
            this.lastFullFateRefreshInstance, territory, this.clientState.Instance, DateTime.UtcNow, FateCacheRefreshInterval);
    }

    private void RecordUiPhase(List<UiPhaseTiming> phases, string name, Action action)
    {
        var stopwatch = Stopwatch.StartNew();
        action();
        stopwatch.Stop();
        var elapsedMs = stopwatch.Elapsed.TotalMilliseconds;
        phases.Add(new UiPhaseTiming(name, elapsedMs));
        this.RecordRuntimeFunctionSample($"UI.{name}", elapsedMs, UiPhaseHotThresholdMs, "UiBuilder phase timing.", reportWarning: false);
    }

    private void TickRuntimeForFrameworkUpdate()
    {
        // Status/install bridge must remain available at the title screen too.
        this.RunRuntimeUiPhase(null, "CliControl", this.TickCliControl);
        // Use the existing framework update; no polling timer or new native hook.
        var teleportPending = true;
        this.RunRuntimeUiPhase(null, "TeleportHandoff", () => teleportPending = this.TickTeleportHandoff());
        if (teleportPending) return;
        if (!this.clientState.IsLoggedIn)
        {
            if (!this.runtimeLogoutHandled)
            {
                this.runtimeLogoutHandled = true;
                var wasArmed = this.farmingRun is not null || this.configuration.EnableContinuousFateAutomation;
                this.farmingRun = null;
                this.configuration.ManagedFarmingRunWasActive = false;
                this.configuration.EnableContinuousFateAutomation = false;
                this.RunRuntimeUiPhase(null, "LogoutOwnedWork", this.CancelFarmingOwnedWork);
                this.RunRuntimeUiPhase(null, "LogoutCombat", this.MovementAutomation.ForceStopAllCombatEngines);
                this.RunRuntimeUiPhase(null, "LogoutMovement", () => this.MovementAutomation.StopMovementInternal(clearRoute: true));
                this.cachedAllFates.Clear(); this.visibleFates.Clear(); this.ResetFateDetectionState();
                if (wasArmed) this.RunRuntimeUiPhase(null, "LogoutSave", this.configuration.Save);
            }
            return;
        }
        if (this.runtimeLogoutHandled && this.configuration.FarmingRun.ShowOnLogin) this.IsOpen = true;
        this.runtimeLogoutHandled = false;
        var player = this.objectTable.LocalPlayer;
        if (player is null || player.IsDead
            || this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas]
            || this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas51]) this.StopTransitRetaliation();
        this.ObserveFarmingDeath();
        if (this.playerState.IsLoaded && player is not null
            && !this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas]
            && !this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas51]
            && this.TickFarmingRevive()) return;
        if (!FateRuntimePolicy.CanTick(true, this.playerState.IsLoaded, player is not null,
            this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas]
                || this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BetweenAreas51], player?.IsDead ?? false)) return;

        if (this.IsWithinStartupRuntimeResumeDelay())
        {
            this.RunRuntimeUiPhase(null, "ProcessRealtimeDiagnostics", this.ProcessRealtimeDiagnostics);
            return;
        }

        this.RunRuntimeUiPhase(null, "RefreshFates", this.RefreshFates);
        if (this.ShouldRunRuntimePhase(ref this.lastGilObservationUtc, TimeSpan.FromMilliseconds(500)))
            this.RunRuntimeUiPhase(null, "ObserveGilSession", this.ObserveGilSession);
        this.RunRuntimeUiPhase(null, "FarmingOwnership", () => this.YieldFarmingToExternalController());
        this.RunRuntimeUiPhase(null, "CharacterFarmingProfile", this.ApplyPendingCharacterFarmingProfile);
        this.RunRuntimeUiPhase(null, "TextAdvance", this.MaintainTextAdvanceScope);
        var handlingCollectionDialogue = false;
        this.RunRuntimeUiPhase(null, "CollectionNpcDialogue", () => handlingCollectionDialogue = this.TryProcessCollectionNpcDialogue());
        if (handlingCollectionDialogue)
        {
            this.RunRuntimeUiPhase(null, "ProcessRealtimeDiagnostics", this.ProcessRealtimeDiagnostics);
            return;
        }
        this.RunRuntimeUiPhase(null, "FarmingRun", this.TickFarmingRun);
        this.RunRuntimeUiPhase(null, "ProgressWatchdog", this.TickProgressWatchdog);
        if (this.teleportHandoff.IsPending) return;
        this.RunRuntimeUiPhase(null, "CombatAdoption", this.AdoptCurrentFateWhenAttacked);

        var defending = false;
        this.RunRuntimeUiPhase(null, "TransitRetaliation", () => defending = this.TickTransitRetaliation());
        if (defending)
        {
            this.RunRuntimeUiPhase(null, "ChocoboCompanion", this.TickChocoboCompanion);
            this.RunRuntimeUiPhase(null, "ProcessRealtimeDiagnostics", this.ProcessRealtimeDiagnostics);
            return;
        }

        this.RunRuntimeUiPhase(null, "ChocoboCompanion", this.TickChocoboCompanion);
        this.RunRuntimeUiPhase(null, "TryProcessManualTeleport", this.TryProcessManualTeleport);
        this.RunRuntimeUiPhase(null, "TryProcessPostFateMount", this.TryProcessPostFateMount);
        this.RunRuntimeUiPhase(null, "TryContinuePendingFateChain", this.TryContinuePendingFateChain);
        this.RunRuntimeUiPhase(null, "TryAutoTrackVisibleFates", this.TryAutoTrackVisibleFates);
        if (this.ShouldRunRuntimePhase(ref this.lastGemstoneCapCheckUtc, TimeSpan.FromSeconds(1)))
        {
            this.RunRuntimeUiPhase(null, "CheckGemstoneCap", this.TryHandleGemstoneCap);
        }
        if (this.configuration.AutoApplyMappedCompletions
            && this.ShouldRunRuntimePhase(ref this.lastPendingCompletionProcessUtc, PendingCompletionProcessInterval))
        {
            this.RunRuntimeUiPhase(null, "TryProcessPendingFateCompletions", this.TryProcessPendingFateCompletions);
        }

        if (this.configuration.EnableContinuousFateAutomation
            && this.ShouldRunRuntimePhase(ref this.lastContinuousAutomationMaintainUtc, ContinuousAutomationInterval))
        {
            this.RunRuntimeUiPhase(null, "TryMaintainContinuousFateAutomation", this.TryMaintainContinuousFateAutomation);
        }

        this.RunRuntimeUiPhase(null, "UpdateMovementController", this.UpdateMovementController);
        this.RunRuntimeUiPhase(null, "ProcessRealtimeDiagnostics", this.ProcessRealtimeDiagnostics);
    }

    private bool IsWithinStartupRuntimeResumeDelay()
        => DateTime.UtcNow - this.loadedUtc < StartupRuntimeResumeDelay;

    private bool ShouldRunRuntimePhase(ref DateTime lastRunUtc, TimeSpan interval)
    {
        var now = DateTime.UtcNow;
        if ((now - lastRunUtc) < interval)
        {
            return false;
        }

        lastRunUtc = now;
        return true;
    }

    private void RunRuntimeUiPhase(List<UiPhaseTiming>? phases, string name, Action action)
    {
        if (phases is not null)
        {
            this.RecordUiPhase(phases, name, action);
            return;
        }

        try
        {
            action();
        }
        catch (Exception ex)
        {
            this.ReportRuntimeError("UI", $"{name} failed.", ex);
            this.OnFarmingRuntimeFailure(name);
        }
    }

    private void ReportSlowUiFrame(IReadOnlyList<UiPhaseTiming> phases, double totalMilliseconds)
    {
        if (totalMilliseconds < UiFrameHitchThresholdMs && !phases.Any(phase => phase.Milliseconds >= UiPhaseHotThresholdMs))
        {
            return;
        }

        var now = DateTime.UtcNow;
        if ((now - this.lastUiHitchReportUtc) < UiHitchReportCooldown)
        {
            return;
        }

        this.lastUiHitchReportUtc = now;
        var hottestPhases = phases
            .OrderByDescending(phase => phase.Milliseconds)
            .Take(4)
            .Select(phase => $"{phase.Name}={phase.Milliseconds:0.0}ms")
            .ToArray();
        var phaseSummary = hottestPhases.Length > 0 ? string.Join(", ", hottestPhases) : "no phase timings";
        this.ReportRuntimeWarning(
            "UI performance",
            $"Slow UiBuilder frame: {totalMilliseconds:0.0}ms. Hot phases: {phaseSummary}.",
            details: $"Total frame time: {totalMilliseconds:0.0}ms",
            showToast: false);
    }

    private void RebuildFateCache(uint territory)
    {
        using var scope = this.ProfileRuntimeFunction(10d, $"territory={territory}");
        if (this.lastFullFateRefreshTerritory != 0 && (this.lastFullFateRefreshTerritory != territory
            || this.lastFullFateRefreshInstance != this.clientState.Instance))
        {
            this.ResetFateDetectionState();
        }

        this.cachedAllFates.Clear();

        var localPlayer = this.objectTable.LocalPlayer;
        var localPosition = localPlayer?.Position ?? Vector3.Zero;
        var hasLocalPosition = localPlayer is not null;
        var refreshUtc = DateTime.UtcNow;
        var zoneName = this.GetZoneName(territory) ?? $"Territory {territory}";

        using (this.ProfileRuntimeScope("RebuildFateCache.ScanFates", 6d, $"territory={territory}", reportWarning: false))
        {
            foreach (var fate in this.fateTable)
            {
                if (fate is null || !this.fateTable.IsValid(fate))
                {
                    continue;
                }

                if (fate.TerritoryType.RowId != territory)
                {
                    continue;
                }

                var distance = hasLocalPosition ? Vector3.Distance(localPosition, fate.Position) : float.MaxValue;
                var name = fate.Name.ToString();
                var preparing = (byte)fate.State == 3;
                var timeRemainingSeconds = preparing ? 0 : Math.Max(0L, fate.TimeRemaining);
                var key = BuildFateKey(fate);
                var displayProgress = this.ResolveDisplayProgress(key, fate.Progress, timeRemainingSeconds);
                var stateLabel = NormalizeFateStateLabel(fate.State.ToString(), displayProgress, timeRemainingSeconds);
                var isLikelyBoss = FateDisplayMath.IsBossObjectiveIcon(fate.GameData.ValueNullable?.Icon ?? 0) || IsLikelyBossFate(name);
                var isFarmPriority = IsFarmPriority(fate.HasBonus, distance, displayProgress, timeRemainingSeconds, isLikelyBoss);
                var priorityScore = ComputePriorityScore(fate.HasBonus, distance, displayProgress, timeRemainingSeconds, isLikelyBoss, isFarmPriority, this.configuration.PreferFarmPrioritySorting, this.configuration.EnablePartyAwareRouting, this.GetPartySize());
                var urgencyLabel = GetUrgencyLabel(priorityScore, timeRemainingSeconds, displayProgress, fate.HasBonus);
                var moduleResolution = this.ResolveStableFateModule(fate.TerritoryType.RowId, name, isLikelyBoss);
                var displayProgressRatio = timeRemainingSeconds > 0
                    ? Math.Min(displayProgress / 100f, 0.98f)
                    : displayProgress / 100f;

                this.cachedAllFates.Add(new FateViewModel(
                    key,
                    fate.TerritoryType.RowId,
                    name,
                    zoneName,
                    moduleResolution.Hints.Behavior,
                    moduleResolution.DisplayName,
                    $"{fate.Level}-{fate.MaxLevel}",
                    displayProgressRatio,
                    $"{displayProgress:0}%",
                    FateLifecyclePolicy.TimerLabel(preparing, timeRemainingSeconds),
                    hasLocalPosition ? $"{distance:0}y" : "--",
                    stateLabel,
                    distance,
                    fate.HasBonus,
                    isLikelyBoss,
                    isFarmPriority,
                    priorityScore,
                    urgencyLabel,
                    GetUrgencyColor(urgencyLabel),
                    timeRemainingSeconds,
                    displayProgress,
                    fate.Position,
                    false,
                    fate.Level) { IsWaitingForStart = preparing, NativeState = (byte)fate.State,
                        CanRoute = FateLifecyclePolicy.CanRoute((byte)fate.State, fate.Progress, timeRemainingSeconds) });
            }
        }

        try
        {
            using (this.ProfileRuntimeScope("RebuildFateCache.DetectDisappearances", 5d, reportWarning: false))
            {
                var currentKeys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var fate in this.cachedAllFates)
                {
                    currentKeys.Add(fate.Key);
                }

                List<string>? removed = null;
                foreach (var key in this.lastSeenFates.Keys)
                {
                    if (currentKeys.Contains(key))
                    {
                        continue;
                    }

                    removed ??= [];
                    removed.Add(key);
                }

                var completionsChanged = false;
                if (removed is not null)
                {
                    foreach (var key in removed)
                    {
                        if (!this.lastSeenFates.TryGetValue(key, out var last))
                        {
                            continue;
                        }

                        try
                        {
                            if (!IsPlausibleFateName(last.Name))
                            {
                                this.pluginLog?.Warning(
                                    "Skipped disappearing FATE completion heuristic for suspicious FATE name {Name} ({Key}).",
                                    last.Name,
                                    last.Key);
                            }
                            else if (this.HasDisappearanceCompletionEvidence(last))
                            {
                                var rec = new FateCompletionRecord
                                {
                                    Key = last.Key,
                                    Name = last.Name,
                                    TerritoryTypeRowId = last.TerritoryTypeRowId,
                                    CompletedUtc = DateTime.UtcNow,
                                };
                                this.configuration.FateCompletions.Add(rec);
                                this.RecordAutomatedActivity("Completions", "Detected pending completion", $"Source=disappearance heuristic; awaiting mapping for {last.Name}.", rec.Key, rec.Name);
                                this.pluginLog?.Information("Detected fate completion: {Name} ({Key})", last.Name, last.Key);
                                this.HandleDetectedFateCompletion(rec);
                                completionsChanged = true;
                            }
                        }
                        catch (Exception ex)
                        {
                            this.ReportRuntimeWarning("FATE refresh", $"Failed processing disappearing FATE completion heuristic for {last.Name}.", ex);
                        }

                        this.lastSeenFates.Remove(key);
                        this.liveFateFirstSeenUtc.Remove(key);
                        this.fateProgressRegressionHolds.Remove(key);
                    }
                }

                if (completionsChanged)
                {
                    this.configuration.Save();
                }

                foreach (var fate in this.cachedAllFates)
                {
                    if (!this.liveFateFirstSeenUtc.ContainsKey(fate.Key))
                    {
                        this.liveFateFirstSeenUtc[fate.Key] = refreshUtc;
                    }

                    this.lastSeenFates[fate.Key] = fate;
                }
            }
        }
        catch (Exception ex)
        {
            this.ReportRuntimeError("FATE refresh", "Refreshing visible FATE state failed.", ex);
        }

        using (this.ProfileRuntimeScope("RebuildFateCache.UpdateSummaries", 4d, reportWarning: false))
        {
            this.MarkNearest(this.cachedAllFates);
            this.Sightings.UpdateSightingsInbox(this.cachedAllFates);
            this.UpdateZoneSnapshots(this.cachedAllFates);
        }

        this.lastFullFateRefreshUtc = refreshUtc;
        this.lastFullFateRefreshTerritory = territory;
        this.lastFullFateRefreshInstance = this.clientState.Instance;
    }

    private bool HasDisappearanceCompletionEvidence(FateViewModel fate)
    {
        if (fate.TerritoryTypeRowId != this.clientState.TerritoryType
            || !FateLifecyclePolicy.CanInferDisappearanceSuccess(fate.NativeState, fate.ProgressPercent))
        {
            return false;
        }

        var activeInteraction = this.activeFateInteraction ?? this.fateContext.ActiveInteraction;
        if (activeInteraction is null || !string.Equals(activeInteraction.FateKey, fate.Key, StringComparison.Ordinal))
        {
            return false;
        }

        return !this.configuration.FateCompletions.Any(completion =>
            string.Equals(completion.Key, fate.Key, StringComparison.Ordinal)
            && Math.Abs((DateTime.UtcNow - completion.CompletedUtc).TotalMinutes) < 5d);
    }

    private void ResetFateDetectionState()
    {
        this.lastSeenFates.Clear();
        this.liveFateFirstSeenUtc.Clear();
        this.fateProgressRegressionHolds.Clear();
        this.battleNpcNamePlateKinds.Clear();
        this.lastFullFateRefreshTerritory = 0;
        this.lastFullFateRefreshInstance = uint.MaxValue;
        this.lastFullFateRefreshUtc = DateTime.MinValue;
    }

    private float ResolveDisplayProgress(string key, float liveProgress, long timeRemainingSeconds)
    {
        var clampedLiveProgress = Math.Clamp(liveProgress, 0f, 100f);
        var now = DateTime.UtcNow;
        if (timeRemainingSeconds <= 0)
        {
            this.fateProgressRegressionHolds.Remove(key);
            return clampedLiveProgress;
        }

        // The client can expose 99.5-100% while the FATE is still live, and the
        // previous rounded label displayed that as complete before the game did.
        // Reserve 100% for an ended/removed FATE.
        clampedLiveProgress = Math.Min(clampedLiveProgress, 99f);

        if (this.IsLiveProgressTrustedForFate(key))
        {
            this.fateProgressRegressionHolds.Remove(key);
            return clampedLiveProgress;
        }

        if (!this.lastSeenFates.TryGetValue(key, out var previous))
        {
            this.fateProgressRegressionHolds.Remove(key);
            return clampedLiveProgress;
        }

        var previousProgress = Math.Clamp(previous.ProgressPercent, 0f, 100f);
        if (previousProgress <= 0f || previousProgress >= 100f)
        {
            this.fateProgressRegressionHolds.Remove(key);
            return clampedLiveProgress;
        }

        if (clampedLiveProgress + 0.5f < previousProgress)
        {
            if (!this.fateProgressRegressionHolds.TryGetValue(key, out var hold)
                || Math.Abs(hold.LiveProgress - clampedLiveProgress) > 0.5f)
            {
                this.fateProgressRegressionHolds[key] = new FateProgressRegressionHold(clampedLiveProgress, now);
                return previousProgress;
            }

            if (now - hold.FirstSeenUtc < FateProgressRegressionHoldDuration)
            {
                return previousProgress;
            }

            this.fateProgressRegressionHolds.Remove(key);
            return clampedLiveProgress;
        }

        this.fateProgressRegressionHolds.Remove(key);
        return clampedLiveProgress;
    }

    private bool IsLiveProgressTrustedForFate(string key)
        => string.Equals(this.selectedFateKey, key, StringComparison.Ordinal)
           || string.Equals(this.activeFateInteraction?.FateKey, key, StringComparison.Ordinal)
           || string.Equals(this.MovementAutomation.activeRoute?.FateKey, key, StringComparison.Ordinal)
           || string.Equals(this.MovementAutomation.activeArrival?.FateKey, key, StringComparison.Ordinal)
           || string.Equals(this.pendingFateChainContinuation?.FateKey, key, StringComparison.Ordinal);
}


