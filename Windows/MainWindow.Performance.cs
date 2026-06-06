using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using static iFate.Windows.FateDisplayHelpers;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private static readonly TimeSpan FateCacheRefreshInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan UiHitchReportCooldown = TimeSpan.FromSeconds(10);
    private const double UiFrameHitchThresholdMs = 100d;
    private const double UiPhaseHotThresholdMs = 25d;

    private readonly List<FateViewModel> cachedAllFates = [];
    private DateTime lastFullFateRefreshUtc = DateTime.MinValue;
    private uint lastFullFateRefreshTerritory;
    private DateTime lastUiHitchReportUtc = DateTime.MinValue;
    private int lastRuntimeUiFrame = -1;

    private readonly record struct UiPhaseTiming(string Name, double Milliseconds);

    private bool ShouldRebuildFateCache(uint territory)
    {
        if (this.cachedAllFates.Count == 0)
        {
            return true;
        }

        if (this.lastFullFateRefreshTerritory != territory)
        {
            return true;
        }

        return (DateTime.UtcNow - this.lastFullFateRefreshUtc) >= FateCacheRefreshInterval;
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

    private void TickRuntimeForCurrentUiFrame(List<UiPhaseTiming>? phases = null)
    {
        var frameCount = ImGui.GetFrameCount();
        if (this.lastRuntimeUiFrame == frameCount)
        {
            return;
        }

        this.lastRuntimeUiFrame = frameCount;
        this.RunRuntimeUiPhase(phases, "RefreshFates", this.RefreshFates);
        this.RunRuntimeUiPhase(phases, "TryProcessManualTeleport", this.TryProcessManualTeleport);
        this.RunRuntimeUiPhase(phases, "TryProcessPostFateMount", this.TryProcessPostFateMount);
        this.RunRuntimeUiPhase(phases, "TryContinuePendingFateChain", this.TryContinuePendingFateChain);
        this.RunRuntimeUiPhase(phases, "TryAutoTrackVisibleFates", this.TryAutoTrackVisibleFates);
        this.RunRuntimeUiPhase(phases, "ScanChatLogs", this.ScanChatLogs);
        this.RunRuntimeUiPhase(phases, "TryProcessPendingFateCompletions", this.TryProcessPendingFateCompletions);
        this.RunRuntimeUiPhase(phases, "TryMaintainContinuousFateAutomation", this.TryMaintainContinuousFateAutomation);
        this.RunRuntimeUiPhase(phases, "UpdateMovementController", this.UpdateMovementController);
        this.RunRuntimeUiPhase(phases, "ProcessRealtimeDiagnostics", this.ProcessRealtimeDiagnostics);
        this.RunRuntimeUiPhase(phases, "UpdatePresenceTelemetrySnapshot", this.UpdatePresenceTelemetrySnapshot);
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
        this.cachedAllFates.Clear();

        var localPlayer = this.objectTable.LocalPlayer;
        var localPosition = localPlayer?.Position ?? Vector3.Zero;
        var hasLocalPosition = localPlayer is not null;
        var refreshUtc = DateTime.UtcNow;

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
                var zone = fate.TerritoryType.ValueNullable;
                var zoneName = zone?.PlaceName.ValueNullable?.Name.ToString() ?? $"Territory {fate.TerritoryType.RowId}";
                var name = fate.Name.ToString();
                var timeRemainingSeconds = Math.Max(0L, fate.TimeRemaining);
                var stateLabel = NormalizeFateStateLabel(fate.State.ToString(), fate.Progress, timeRemainingSeconds);
                var isLikelyBoss = IsLikelyBossFate(name);
                var isFarmPriority = IsFarmPriority(fate.HasBonus, distance, fate.Progress, timeRemainingSeconds, isLikelyBoss);
                var priorityScore = ComputePriorityScore(fate.HasBonus, distance, fate.Progress, timeRemainingSeconds, isLikelyBoss, isFarmPriority, this.configuration.PreferFarmPrioritySorting, this.configuration.EnablePartyAwareRouting, this.GetPartySize());
                var urgencyLabel = GetUrgencyLabel(priorityScore, timeRemainingSeconds, fate.Progress, fate.HasBonus);
                var moduleResolution = this.ResolveStableFateModule(fate.TerritoryType.RowId, name, isLikelyBoss);

                this.cachedAllFates.Add(new FateViewModel(
                    BuildFateKey(fate),
                    fate.TerritoryType.RowId,
                    name,
                    zoneName,
                    moduleResolution.Hints.Behavior,
                    moduleResolution.DisplayName,
                    $"{fate.Level}-{fate.MaxLevel}",
                    fate.Progress / 100f,
                    $"{fate.Progress}%",
                    FormatTimeRemaining(timeRemainingSeconds),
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
                    fate.Progress,
                    fate.Position,
                    false,
                    fate.Level));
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
                            else if (last.ProgressPercent >= 95f || last.TimeRemainingSeconds <= 10)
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
    }
}
