using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Dalamud.Plugin.Services;
using iFate.Windows;

namespace iFate.Services;

internal sealed class RoutePlannerService
{
    private readonly MainWindow mainWindow;

    public RoutePlannerService(MainWindow mainWindow)
    {
        this.mainWindow = mainWindow;
    }

    internal const string RoutePlannerStateFile = "route-planner-state.json";
    internal bool showRoutePlannerPopup = false;
    internal string routePlannerSelectedZoneName = string.Empty;
    internal bool routePlannerShowOnlyLive = true;
    internal bool routePlannerShowOnlyCurrentZone = false;
    internal bool routePlannerPrioritizeBoss = true;
    internal bool routePlannerAutoSyncPlannerZone = true;
    internal bool routePlannerEnableMultiHop = true;
    internal bool routePlannerFavorSameZoneChain = true;
    internal bool routePlannerAvoidDuplicateZonesInChain = false;
    internal int routePlannerSequenceLength = 4;
    internal RoutePlannerState? routePlannerState;
    internal IReadOnlyList<RoutePlannerZoneSummary> routePlannerZoneSummariesCache = [];
    internal string routePlannerZoneSummariesSignature = string.Empty;
    internal bool routePlannerZoneSummariesRefreshInFlight;
    private bool routePlannerStateReadFailed;
    internal readonly object routePlannerZoneSummariesGate = new();

    internal sealed class RoutePlannerZoneProgress
    {
        public int Completed { get; set; }
        public int ManualSkips { get; set; }
        public DateTime LastUpdatedUtc { get; set; }
    }

    internal sealed class RoutePlannerState
    {
        public string CurrentZoneName { get; set; } = string.Empty;
        public Dictionary<string, RoutePlannerZoneProgress> ZoneProgress { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Log { get; set; } = [];
    }

    internal sealed record RoutePlannerZoneSummary(
        string ZoneName,
        uint TerritoryTypeRowId,
        int TotalFates,
        int LiveFates,
        int BossLive,
        int BonusLive,
        int FarmLive,
        int Completed,
        int ManualSkips,
        int ZoneScore);

    internal sealed record RoutePlannerCandidate(
        MainWindow.FateViewModel Fate,
        int Score,
        int ZoneRank,
        bool HasMapLink,
        uint MapId,
        Vector2 MapCoordinates,
        string Reason);

    internal sealed record RoutePlannerRouteStep(
        RoutePlannerCandidate Candidate,
        int AdjustedScore,
        int TravelPenalty,
        int ZonePenalty,
        int ChainBonus,
        int CumulativeScore);

    internal sealed record RoutePlannerRoutePlan(
        IReadOnlyList<RoutePlannerRouteStep> Steps,
        int TotalScore,
        string Summary);

    internal void EnsureRoutePlannerLoaded()
    {
        if (this.routePlannerState is not null)
        {
            this.EnsureRoutePlannerZoneProgress();
            this.SyncPlannerCurrentZoneFromConfiguration();
            return;
        }

        this.routePlannerState = new RoutePlannerState();
        this.LoadRoutePlannerState();
        this.EnsureRoutePlannerZoneProgress();
        this.SyncPlannerCurrentZoneFromConfiguration();
    }

    internal void LoadRoutePlannerState()
    {
        if (this.routePlannerState is null)
        {
            return;
        }

        try
        {
            var path = this.GetRoutePlannerStatePath();
            if (!File.Exists(path))
            {
                return;
            }

            var json = File.ReadAllText(path);
            var loaded = JsonSerializer.Deserialize<RoutePlannerState>(json);
            if (loaded is null)
            {
                throw new InvalidDataException("Route planner state contains null.");
            }

            loaded.ZoneProgress ??= new Dictionary<string, RoutePlannerZoneProgress>(StringComparer.OrdinalIgnoreCase);
            loaded.ZoneProgress = loaded.ZoneProgress.Where(pair => pair.Value is not null)
                .GroupBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First().Value, StringComparer.OrdinalIgnoreCase);
            loaded.Log ??= [];
            this.routePlannerState = loaded;
        }
        catch (Exception ex)
        {
            this.routePlannerStateReadFailed = true;
            this.mainWindow.pluginLog?.Warning(ex, "Route planner state could not be loaded; preserving the original file and disabling writes for this session.");
        }
    }

    internal void SaveRoutePlannerState()
    {
        if (this.routePlannerState is null || this.routePlannerStateReadFailed)
        {
            return;
        }

        try
        {
            var configDir = this.mainWindow.pluginInterface.ConfigDirectory.FullName;
            Directory.CreateDirectory(configDir);
            var path = this.GetRoutePlannerStatePath();
            var options = new JsonSerializerOptions { WriteIndented = true };
            AtomicFile.WriteAllText(path, JsonSerializer.Serialize(this.routePlannerState, options));
        }
        catch (Exception ex)
        {
            this.mainWindow.pluginLog?.Warning(ex, "Route planner state could not be saved.");
        }
    }

    internal string GetRoutePlannerStatePath()
        => Path.Combine(this.mainWindow.pluginInterface.ConfigDirectory.FullName, RoutePlannerStateFile);

    internal void EnsureRoutePlannerZoneProgress()
    {
        if (this.routePlannerState is null)
        {
            return;
        }

        var changed = false;
        foreach (var territory in this.mainWindow.visibleFates.Select(fate => fate.TerritoryTypeRowId).Distinct())
        {
            var zoneName = this.mainWindow.GetZoneName(territory);
            if (string.IsNullOrWhiteSpace(zoneName))
            {
                continue;
            }

            if (!this.routePlannerState.ZoneProgress.ContainsKey(zoneName))
            {
                this.routePlannerState.ZoneProgress[zoneName] = new RoutePlannerZoneProgress();
                changed = true;
            }
        }

        if (changed)
        {
            this.SaveRoutePlannerState();
        }
    }

    internal void SyncPlannerCurrentZoneFromConfiguration()
    {
        if (this.routePlannerState is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(this.routePlannerState.CurrentZoneName))
        {
            var territoryFromConfig = uint.TryParse(this.mainWindow.configuration.PlannerCurrentZoneId, out var parsedTerritory)
                ? parsedTerritory
                : 0u;
            var fromConfigName = territoryFromConfig == 0 ? null : this.mainWindow.GetZoneName(territoryFromConfig);
            if (!string.IsNullOrWhiteSpace(fromConfigName))
            {
                this.routePlannerState.CurrentZoneName = fromConfigName!;
            }
            else
            {
                this.routePlannerState.CurrentZoneName = this.mainWindow.GetZoneName(this.mainWindow.clientState.TerritoryType) ?? string.Empty;
            }
        }

        if (string.IsNullOrWhiteSpace(this.routePlannerSelectedZoneName))
        {
            this.routePlannerSelectedZoneName = this.routePlannerState.CurrentZoneName;
        }
    }

    internal void AddRoutePlannerLog(string message)
    {
        if (this.routePlannerState is null)
        {
            return;
        }

        var now = DateTime.UtcNow;
        this.routePlannerState.Log.Insert(0, $"[{now:HH:mm:ss}] {message}");
        if (this.routePlannerState.Log.Count > 200)
        {
            this.routePlannerState.Log.RemoveRange(200, this.routePlannerState.Log.Count - 200);
        }
    }

    internal IReadOnlyList<RoutePlannerZoneSummary> BuildRoutePlannerZoneSummaries()
    {
        EnsureRoutePlannerLoaded();
        if (this.routePlannerState is null)
        {
            return [];
        }

        var signature = string.Join('|', this.mainWindow.visibleFates
            .Select(f => $"{f.TerritoryTypeRowId}:{f.Key}:{f.ProgressPercent:0}:{f.TimeRemainingSeconds}")
            .OrderBy(static x => x, StringComparer.Ordinal));
        signature += $"|boss={this.routePlannerPrioritizeBoss}|zone={this.mainWindow.clientState.TerritoryType}|"
            + string.Join('|', this.routePlannerState.ZoneProgress.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .Select(pair => $"{pair.Key}:{pair.Value.Completed}:{pair.Value.ManualSkips}"));

        lock (this.routePlannerZoneSummariesGate)
        {
            if (string.Equals(this.routePlannerZoneSummariesSignature, signature, StringComparison.Ordinal))
            {
                return this.routePlannerZoneSummariesCache;
            }

            if (!this.routePlannerZoneSummariesRefreshInFlight)
            {
                this.routePlannerZoneSummariesRefreshInFlight = true;
                var fatesSnapshot = this.mainWindow.visibleFates.ToArray();
                var progressSnapshot = this.routePlannerState.ZoneProgress
                    .ToDictionary(
                        static kvp => kvp.Key,
                        static kvp => (kvp.Value.Completed, kvp.Value.ManualSkips),
                        StringComparer.OrdinalIgnoreCase);
                var prioritizeBoss = this.routePlannerPrioritizeBoss;

                this.mainWindow.Run(() =>
                {
                    try
                    {
                        var summaries = fatesSnapshot
                            .GroupBy(fate => fate.TerritoryTypeRowId)
                            .Select(group =>
                            {
                                var zoneName = group.First().ZoneName;
                                var progress = progressSnapshot.TryGetValue(zoneName, out var p)
                                    ? p
                                    : (Completed: 0, ManualSkips: 0);
                                var totalFates = group.Count();
                                var liveFates = group.Count(fate => fate.TimeRemainingSeconds > 0 && fate.ProgressPercent < 100f);
                                var bossLive = group.Count(fate => fate.IsLikelyBoss && fate.TimeRemainingSeconds > 0 && fate.ProgressPercent < 100f);
                                var bonusLive = group.Count(fate => fate.HasBonus && fate.TimeRemainingSeconds > 0 && fate.ProgressPercent < 100f);
                                var farmLive = group.Count(fate => fate.IsFarmPriority && fate.TimeRemainingSeconds > 0 && fate.ProgressPercent < 100f);
                                var bossWeight = prioritizeBoss ? 140 : 110;
                                var zoneScore = (liveFates * 18)
                                    + (bossLive * bossWeight)
                                    + (bonusLive * 35)
                                    + (farmLive * 30)
                                    - (progress.Completed * 10)
                                    - (progress.ManualSkips * 6);

                                return new RoutePlannerZoneSummary(
                                    zoneName,
                                    group.Key,
                                    totalFates,
                                    liveFates,
                                    bossLive,
                                    bonusLive,
                                    farmLive,
                                    progress.Completed,
                                    progress.ManualSkips,
                                    zoneScore);
                            })
                            .OrderByDescending(summary => summary.ZoneScore)
                            .ThenBy(summary => summary.ZoneName, StringComparer.OrdinalIgnoreCase)
                            .ToArray();

                        lock (this.routePlannerZoneSummariesGate)
                        {
                            this.routePlannerZoneSummariesCache = summaries;
                            this.routePlannerZoneSummariesSignature = signature;
                            this.routePlannerZoneSummariesRefreshInFlight = false;
                        }
                    }
                    catch
                    {
                        lock (this.routePlannerZoneSummariesGate)
                        {
                            this.routePlannerZoneSummariesRefreshInFlight = false;
                        }
                    }
                });
            }

            return this.routePlannerZoneSummariesCache;
        }
    }

    internal RoutePlannerZoneProgress GetOrCreateRoutePlannerZoneProgress(string zoneName)
    {
        if (this.routePlannerState is null)
        {
            return new RoutePlannerZoneProgress();
        }

        if (!this.routePlannerState.ZoneProgress.TryGetValue(zoneName, out var progress))
        {
            progress = new RoutePlannerZoneProgress();
            this.routePlannerState.ZoneProgress[zoneName] = progress;
        }

        return progress;
    }

    internal IReadOnlyList<RoutePlannerCandidate> BuildRoutePlannerCandidates()
    {
        var zoneSummaries = this.BuildRoutePlannerZoneSummaries();
        if (zoneSummaries.Count == 0)
        {
            return [];
        }

        Dictionary<uint, int> zoneRank = [];
        for (var index = 0; index < zoneSummaries.Count; index++)
        {
            zoneRank[zoneSummaries[index].TerritoryTypeRowId] = index;
        }

        var candidates = new List<RoutePlannerCandidate>(this.mainWindow.visibleFates.Count);
        foreach (var fate in this.mainWindow.visibleFates)
        {
            if (!fate.CanRoute) continue;
            if (this.routePlannerShowOnlyLive
                && (fate.TimeRemainingSeconds <= 0 || fate.ProgressPercent >= 100f))
            {
                continue;
            }

            var zoneName = this.mainWindow.GetZoneName(fate.TerritoryTypeRowId) ?? fate.ZoneName;
            if (this.routePlannerShowOnlyCurrentZone
                && !string.Equals(zoneName, this.routePlannerState?.CurrentZoneName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var zonePlacement = zoneRank.TryGetValue(fate.TerritoryTypeRowId, out var placement) ? placement : zoneSummaries.Count;
            var score = fate.PriorityScore + Math.Max(0, 120 - (zonePlacement * 15));
            if (fate.IsLikelyBoss && this.routePlannerPrioritizeBoss)
            {
                score += 140;
            }
            else if (fate.IsLikelyBoss)
            {
                score += 110;
            }

            if (fate.HasBonus)
            {
                score += 30;
            }

            if (fate.IsFarmPriority)
            {
                score += 25;
            }

            if (fate.IsNearest)
            {
                score += 20;
            }

            if (fate.TerritoryTypeRowId == this.mainWindow.clientState.TerritoryType)
            {
                score += 15;
            }

            if (fate.TimeRemainingSeconds > 0 && fate.TimeRemainingSeconds <= 180)
            {
                score += 18;
            }

            if (fate.TimeRemainingSeconds > 0 && fate.TimeRemainingSeconds <= 90)
            {
                score += 12;
            }

            var hasMap = this.mainWindow.TryBuildMapLink(fate, out var mapId, out var mapCoordinates, out _);
            var reason = this.BuildRoutePlannerReason(fate, zonePlacement + 1);
            candidates.Add(new RoutePlannerCandidate(fate, score, zonePlacement + 1, hasMap, mapId, mapCoordinates, reason));
        }

        candidates.Sort(static (left, right) =>
        {
            var scoreComparison = right.Score.CompareTo(left.Score);
            if (scoreComparison != 0)
            {
                return scoreComparison;
            }

            var zoneComparison = left.ZoneRank.CompareTo(right.ZoneRank);
            if (zoneComparison != 0)
            {
                return zoneComparison;
            }

            return left.Fate.Distance.CompareTo(right.Fate.Distance);
        });

        return candidates;
    }

    internal string BuildRoutePlannerReason(MainWindow.FateViewModel fate, int zoneRank)
    {
        var tags = new List<string>(4)
        {
            $"zone rank {zoneRank}",
        };

        if (fate.IsLikelyBoss)
        {
            tags.Add("boss");
        }

        if (fate.HasBonus)
        {
            tags.Add("bonus");
        }

        if (fate.IsFarmPriority)
        {
            tags.Add("farm");
        }

        if (fate.IsNearest)
        {
            tags.Add("nearest");
        }

        return string.Join(" | ", tags);
    }

    internal IReadOnlyList<RoutePlannerRoutePlan> BuildRoutePlannerRoutePlans(
        IReadOnlyList<RoutePlannerCandidate> candidates,
        int maxPlans = 3)
    {
        if (candidates.Count == 0)
        {
            return [];
        }

        var starts = candidates.Take(Math.Min(8, candidates.Count)).ToList();
        var targetLength = Math.Clamp(this.routePlannerSequenceLength, 2, 6);
        var plans = new List<RoutePlannerRoutePlan>(maxPlans * 2);

        foreach (var start in starts)
        {
            var route = this.BuildGreedyRouteFrom(start, candidates, targetLength);
            if (route is null || route.Steps.Count == 0)
            {
                continue;
            }

            plans.Add(route);
        }

        if (plans.Count == 0)
        {
            return [];
        }

        plans = plans
            .OrderByDescending(plan => plan.TotalScore)
            .ThenBy(plan => plan.Steps.Count)
            .ToList();

        var unique = new List<RoutePlannerRoutePlan>(maxPlans);
        var seenSignatures = new HashSet<string>(StringComparer.Ordinal);
        foreach (var plan in plans)
        {
            var signature = string.Join(">", plan.Steps.Select(step => step.Candidate.Fate.Key));
            if (!seenSignatures.Add(signature))
            {
                continue;
            }

            unique.Add(plan);
            if (unique.Count >= maxPlans)
            {
                break;
            }
        }

        return unique;
    }

    internal RoutePlannerRoutePlan? BuildGreedyRouteFrom(
        RoutePlannerCandidate start,
        IReadOnlyList<RoutePlannerCandidate> pool,
        int targetLength)
    {
        var usedFates = new HashSet<string>(StringComparer.Ordinal) { start.Fate.Key };
        var usedZones = new HashSet<uint> { start.Fate.TerritoryTypeRowId };
        var steps = new List<RoutePlannerRouteStep>(targetLength);

        var firstAdjusted = start.Score;
        steps.Add(new RoutePlannerRouteStep(
            start,
            firstAdjusted,
            TravelPenalty: 0,
            ZonePenalty: 0,
            ChainBonus: 0,
            CumulativeScore: firstAdjusted));

        var cumulative = firstAdjusted;
        var current = start;
        while (steps.Count < targetLength)
        {
            RoutePlannerCandidate? best = null;
            var bestAdjusted = int.MinValue;
            var bestTravelPenalty = 0;
            var bestZonePenalty = 0;
            var bestChainBonus = 0;

            foreach (var candidate in pool)
            {
                if (usedFates.Contains(candidate.Fate.Key))
                {
                    continue;
                }

                var travelPenalty = this.ComputeRoutePlannerTravelPenalty(current, candidate);
                var zonePenalty = this.ComputeRoutePlannerZonePenalty(current, candidate, usedZones);
                var chainBonus = this.ComputeRoutePlannerChainBonus(current, candidate, steps.Count);
                var adjusted = candidate.Score - travelPenalty - zonePenalty + chainBonus;
                if (adjusted > bestAdjusted)
                {
                    bestAdjusted = adjusted;
                    best = candidate;
                    bestTravelPenalty = travelPenalty;
                    bestZonePenalty = zonePenalty;
                    bestChainBonus = chainBonus;
                }
            }

            if (best is null)
            {
                break;
            }

            cumulative += bestAdjusted;
            steps.Add(new RoutePlannerRouteStep(
                best,
                bestAdjusted,
                bestTravelPenalty,
                bestZonePenalty,
                bestChainBonus,
                cumulative));
            usedFates.Add(best.Fate.Key);
            usedZones.Add(best.Fate.TerritoryTypeRowId);
            current = best;
        }

        var summary = this.BuildRoutePlanSummary(steps, cumulative);
        return new RoutePlannerRoutePlan(steps, cumulative, summary);
    }

    internal int ComputeRoutePlannerTravelPenalty(RoutePlannerCandidate from, RoutePlannerCandidate to)
    {
        var sameZone = from.Fate.TerritoryTypeRowId == to.Fate.TerritoryTypeRowId;
        var distanceDelta = sameZone ? Vector3.Distance(from.Fate.Position, to.Fate.Position) : 0f;
        var distancePenalty = (int)MathF.Min(90f, distanceDelta * 3.25f);
        if (sameZone)
        {
            return Math.Max(0, distancePenalty - 10);
        }

        return 42 + distancePenalty;
    }

    internal int ComputeRoutePlannerZonePenalty(RoutePlannerCandidate from, RoutePlannerCandidate to, HashSet<uint> usedZones)
    {
        if (from.Fate.TerritoryTypeRowId == to.Fate.TerritoryTypeRowId)
        {
            return 0;
        }

        var penalty = 18;
        if (this.routePlannerAvoidDuplicateZonesInChain && usedZones.Contains(to.Fate.TerritoryTypeRowId))
        {
            penalty += 32;
        }

        return penalty;
    }

    internal int ComputeRoutePlannerChainBonus(RoutePlannerCandidate from, RoutePlannerCandidate to, int stepIndex)
    {
        var bonus = 0;
        if (this.routePlannerFavorSameZoneChain
            && from.Fate.TerritoryTypeRowId == to.Fate.TerritoryTypeRowId)
        {
            bonus += 26;
        }

        if (to.Fate.IsLikelyBoss)
        {
            bonus += this.routePlannerPrioritizeBoss ? 24 : 12;
        }

        if (to.Fate.TimeRemainingSeconds > 0 && to.Fate.TimeRemainingSeconds <= 180)
        {
            bonus += 12;
        }

        if (stepIndex <= 1 && to.Fate.IsFarmPriority)
        {
            bonus += 8;
        }

        return bonus;
    }

    internal string BuildRoutePlanSummary(IReadOnlyList<RoutePlannerRouteStep> steps, int totalScore)
    {
        if (steps.Count == 0)
        {
            return "No route.";
        }

        var zoneSwitches = 0;
        for (var index = 1; index < steps.Count; index++)
        {
            if (steps[index - 1].Candidate.Fate.TerritoryTypeRowId != steps[index].Candidate.Fate.TerritoryTypeRowId)
            {
                zoneSwitches++;
            }
        }

        return $"steps {steps.Count} | total {totalScore} | zone switches {zoneSwitches}";
    }

    internal (string text, string hint) GetPlannerSuggestion()
    {
        var candidates = this.BuildRoutePlannerCandidates();
        if (candidates.Count == 0)
        {
            return ("No eligible FATE candidates right now.", "Wait for respawns or disable live-only filtering.");
        }

        var top = candidates[0];
        var currentZoneName = this.routePlannerState?.CurrentZoneName ?? string.Empty;
        var targetZoneName = this.mainWindow.GetZoneName(top.Fate.TerritoryTypeRowId) ?? top.Fate.ZoneName;
        var stay = string.Equals(currentZoneName, targetZoneName, StringComparison.OrdinalIgnoreCase);

        if (stay)
        {
            return ($"Stay in {targetZoneName} and run {top.Fate.Name}", $"Top score {top.Score} ({top.Reason}).");
        }

        return ($"Rotate to {targetZoneName} and run {top.Fate.Name}", $"Top score {top.Score} ({top.Reason}).");
    }


}
