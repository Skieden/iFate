using System.Numerics;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const string RoutePlannerStateFile = "route-planner-state.json";
    private bool showRoutePlannerPopup = false;
    private string routePlannerSelectedZoneName = string.Empty;
    private bool routePlannerShowOnlyLive = true;
    private bool routePlannerShowOnlyCurrentZone = false;
    private bool routePlannerPrioritizeBoss = true;
    private bool routePlannerAutoSyncPlannerZone = true;
    private bool routePlannerEnableMultiHop = true;
    private bool routePlannerFavorSameZoneChain = true;
    private bool routePlannerAvoidDuplicateZonesInChain = false;
    private int routePlannerSequenceLength = 4;
    private RoutePlannerState? routePlannerState;
    private IReadOnlyList<RoutePlannerZoneSummary> routePlannerZoneSummariesCache = [];
    private string routePlannerZoneSummariesSignature = string.Empty;
    private bool routePlannerZoneSummariesRefreshInFlight;
    private readonly object routePlannerZoneSummariesGate = new();

    private sealed class RoutePlannerZoneProgress
    {
        public int Completed { get; set; }
        public int ManualSkips { get; set; }
        public DateTime LastUpdatedUtc { get; set; }
    }

    private sealed class RoutePlannerState
    {
        public string CurrentZoneName { get; set; } = string.Empty;
        public Dictionary<string, RoutePlannerZoneProgress> ZoneProgress { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Log { get; set; } = [];
    }

    private sealed record RoutePlannerZoneSummary(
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

    private sealed record RoutePlannerCandidate(
        FateViewModel Fate,
        int Score,
        int ZoneRank,
        bool HasMapLink,
        uint MapId,
        Vector2 MapCoordinates,
        string Reason);

    private sealed record RoutePlannerRouteStep(
        RoutePlannerCandidate Candidate,
        int AdjustedScore,
        int TravelPenalty,
        int ZonePenalty,
        int ChainBonus,
        int CumulativeScore);

    private sealed record RoutePlannerRoutePlan(
        IReadOnlyList<RoutePlannerRouteStep> Steps,
        int TotalScore,
        string Summary);

    private void EnsureRoutePlannerLoaded()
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

    private void LoadRoutePlannerState()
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
                return;
            }

            loaded.ZoneProgress ??= new Dictionary<string, RoutePlannerZoneProgress>(StringComparer.OrdinalIgnoreCase);
            loaded.Log ??= [];
            this.routePlannerState = loaded;
        }
        catch
        {
        }
    }

    private void SaveRoutePlannerState()
    {
        if (this.routePlannerState is null)
        {
            return;
        }

        try
        {
            var configDir = this.pluginInterface.ConfigDirectory.FullName;
            Directory.CreateDirectory(configDir);
            var path = this.GetRoutePlannerStatePath();
            var options = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(path, JsonSerializer.Serialize(this.routePlannerState, options));
        }
        catch
        {
        }
    }

    private string GetRoutePlannerStatePath()
        => Path.Combine(this.pluginInterface.ConfigDirectory.FullName, RoutePlannerStateFile);

    private void EnsureRoutePlannerZoneProgress()
    {
        if (this.routePlannerState is null)
        {
            return;
        }

        var changed = false;
        foreach (var territory in this.visibleFates.Select(fate => fate.TerritoryTypeRowId).Distinct())
        {
            var zoneName = this.GetZoneName(territory);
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

    private void SyncPlannerCurrentZoneFromConfiguration()
    {
        if (this.routePlannerState is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(this.routePlannerState.CurrentZoneName))
        {
            var territoryFromConfig = uint.TryParse(this.configuration.PlannerCurrentZoneId, out var parsedTerritory)
                ? parsedTerritory
                : 0u;
            var fromConfigName = territoryFromConfig == 0 ? null : this.GetZoneName(territoryFromConfig);
            if (!string.IsNullOrWhiteSpace(fromConfigName))
            {
                this.routePlannerState.CurrentZoneName = fromConfigName!;
            }
            else
            {
                this.routePlannerState.CurrentZoneName = this.GetZoneName(this.clientState.TerritoryType) ?? string.Empty;
            }
        }

        if (string.IsNullOrWhiteSpace(this.routePlannerSelectedZoneName))
        {
            this.routePlannerSelectedZoneName = this.routePlannerState.CurrentZoneName;
        }
    }

    private void AddRoutePlannerLog(string message)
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

    private IReadOnlyList<RoutePlannerZoneSummary> BuildRoutePlannerZoneSummaries()
    {
        EnsureRoutePlannerLoaded();
        if (this.routePlannerState is null)
        {
            return [];
        }

        var signature = string.Join('|', this.visibleFates
            .Select(f => $"{f.TerritoryTypeRowId}:{f.Key}:{f.ProgressPercent:0}:{f.TimeRemainingSeconds}")
            .OrderBy(static x => x, StringComparer.Ordinal));

        lock (this.routePlannerZoneSummariesGate)
        {
            if (string.Equals(this.routePlannerZoneSummariesSignature, signature, StringComparison.Ordinal)
                && this.routePlannerZoneSummariesCache.Count > 0)
            {
                return this.routePlannerZoneSummariesCache;
            }

            if (!this.routePlannerZoneSummariesRefreshInFlight)
            {
                this.routePlannerZoneSummariesRefreshInFlight = true;
                var fatesSnapshot = this.visibleFates.ToArray();
                var progressSnapshot = this.routePlannerState.ZoneProgress
                    .ToDictionary(
                        static kvp => kvp.Key,
                        static kvp => (kvp.Value.Completed, kvp.Value.ManualSkips),
                        StringComparer.OrdinalIgnoreCase);
                var prioritizeBoss = this.routePlannerPrioritizeBoss;

                this.Run(() =>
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

    private RoutePlannerZoneProgress GetOrCreateRoutePlannerZoneProgress(string zoneName)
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

    private int ComputeRoutePlannerZoneScore(
        int liveFates,
        int bossLive,
        int bonusLive,
        int farmLive,
        int completed,
        int manualSkips)
    {
        var bossWeight = this.routePlannerPrioritizeBoss ? 140 : 110;
        return (liveFates * 18)
            + (bossLive * bossWeight)
            + (bonusLive * 35)
            + (farmLive * 30)
            - (completed * 10)
            - (manualSkips * 6);
    }

    private IReadOnlyList<RoutePlannerCandidate> BuildRoutePlannerCandidates()
    {
        var zoneSummaries = this.BuildRoutePlannerZoneSummaries();
        if (zoneSummaries.Count == 0)
        {
            return [];
        }

        var zoneRank = new Dictionary<uint, int>();
        for (var index = 0; index < zoneSummaries.Count; index++)
        {
            zoneRank[zoneSummaries[index].TerritoryTypeRowId] = index;
        }

        var candidates = new List<RoutePlannerCandidate>(this.visibleFates.Count);
        foreach (var fate in this.visibleFates)
        {
            if (this.routePlannerShowOnlyLive
                && (fate.TimeRemainingSeconds <= 0 || fate.ProgressPercent >= 100f))
            {
                continue;
            }

            var zoneName = this.GetZoneName(fate.TerritoryTypeRowId) ?? fate.ZoneName;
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

            if (fate.TerritoryTypeRowId == this.clientState.TerritoryType)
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

            var hasMap = this.TryBuildMapLink(fate, out var mapId, out var mapCoordinates, out _);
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

    private string BuildRoutePlannerReason(FateViewModel fate, int zoneRank)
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

    private IReadOnlyList<RoutePlannerRoutePlan> BuildRoutePlannerRoutePlans(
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

    private RoutePlannerRoutePlan? BuildGreedyRouteFrom(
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

    private int ComputeRoutePlannerTravelPenalty(RoutePlannerCandidate from, RoutePlannerCandidate to)
    {
        var sameZone = from.Fate.TerritoryTypeRowId == to.Fate.TerritoryTypeRowId;
        var distanceDelta = Math.Max(0f, to.Fate.Distance - from.Fate.Distance);
        var distancePenalty = (int)MathF.Min(90f, distanceDelta * 3.25f);
        if (sameZone)
        {
            return Math.Max(0, distancePenalty - 10);
        }

        return 42 + distancePenalty;
    }

    private int ComputeRoutePlannerZonePenalty(RoutePlannerCandidate from, RoutePlannerCandidate to, HashSet<uint> usedZones)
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

    private int ComputeRoutePlannerChainBonus(RoutePlannerCandidate from, RoutePlannerCandidate to, int stepIndex)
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

    private string BuildRoutePlanSummary(IReadOnlyList<RoutePlannerRouteStep> steps, int totalScore)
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

    private (string text, string hint) GetPlannerSuggestion()
    {
        var candidates = this.BuildRoutePlannerCandidates();
        if (candidates.Count == 0)
        {
            return ("No eligible FATE candidates right now.", "Wait for respawns or disable live-only filtering.");
        }

        var top = candidates[0];
        var currentZoneName = this.routePlannerState?.CurrentZoneName ?? string.Empty;
        var targetZoneName = this.GetZoneName(top.Fate.TerritoryTypeRowId) ?? top.Fate.ZoneName;
        var stay = string.Equals(currentZoneName, targetZoneName, StringComparison.OrdinalIgnoreCase);

        if (stay)
        {
            return ($"Stay in {targetZoneName} and run {top.Fate.Name}", $"Top score {top.Score} ({top.Reason}).");
        }

        return ($"Rotate to {targetZoneName} and run {top.Fate.Name}", $"Top score {top.Score} ({top.Reason}).");
    }

    private void DrawRoutePlannerTab()
    {
        EnsureRoutePlannerLoaded();
        if (this.routePlannerState is null)
        {
            return;
        }

        var zoneSummaries = this.BuildRoutePlannerZoneSummaries();
        var candidates = this.BuildRoutePlannerCandidates();
        var routePlans = this.routePlannerEnableMultiHop
            ? this.BuildRoutePlannerRoutePlans(candidates)
            : [];
        var suggestion = this.GetPlannerSuggestion();

        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "FATE Route Planner");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Redesigned planner: every live FATE across every visible map, ranked globally.");
        ImGui.Spacing();

        if (ImGui.BeginTable("RoutePlannerFilters", 4, ImGuiTableFlags.SizingStretchSame))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.Checkbox("Live only", ref this.routePlannerShowOnlyLive);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Current zone only", ref this.routePlannerShowOnlyCurrentZone);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Prioritize bosses", ref this.routePlannerPrioritizeBoss);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Auto-sync planner zone", ref this.routePlannerAutoSyncPlannerZone);
            ImGui.EndTable();
        }

        if (ImGui.BeginTable("RoutePlannerRouteTuning", 4, ImGuiTableFlags.SizingStretchSame))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.Checkbox("Enable multi-hop route", ref this.routePlannerEnableMultiHop);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Favor same-zone chaining", ref this.routePlannerFavorSameZoneChain);
            ImGui.TableNextColumn();
            ImGui.Checkbox("Avoid duplicate zones in chain", ref this.routePlannerAvoidDuplicateZonesInChain);
            ImGui.TableNextColumn();
            ImGui.SetNextItemWidth(-1f);
            ImGui.SliderInt("##RoutePlannerSequenceLength", ref this.routePlannerSequenceLength, 2, 6, $"Route length: {this.routePlannerSequenceLength}");
            ImGui.EndTable();
        }

        ImGui.Spacing();
        ImGui.TextWrapped($"Suggested next move: {suggestion.text}");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), suggestion.hint);
        ImGui.Spacing();

        if (ImGui.Button("Reset planner session"))
        {
            this.routePlannerState.ZoneProgress.Clear();
            this.routePlannerState.Log.Clear();
            this.routePlannerState.CurrentZoneName = this.GetZoneName(this.clientState.TerritoryType) ?? string.Empty;
            this.routePlannerSelectedZoneName = this.routePlannerState.CurrentZoneName;
            this.AddRoutePlannerLog("Planner session reset.");
            this.SaveRoutePlannerState();
        }

        ImGui.SameLine();
        if (ImGui.Button("Set planner zone to current territory"))
        {
            var zoneName = this.GetZoneName(this.clientState.TerritoryType) ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(zoneName))
            {
                this.routePlannerState.CurrentZoneName = zoneName;
                this.routePlannerSelectedZoneName = zoneName;
                this.configuration.PlannerCurrentZoneId = this.clientState.TerritoryType.ToString();
                this.configuration.Save();
                this.AddRoutePlannerLog($"Planner zone set to {zoneName}.");
                this.SaveRoutePlannerState();
            }
        }

        ImGui.Spacing();
        if (this.routePlannerEnableMultiHop)
        {
            this.DrawRoutePlannerRoutePlans(routePlans);
            ImGui.Spacing();
        }

        if (ImGui.BeginTable("RoutePlannerSummary", 2, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("Zones", ImGuiTableColumnFlags.WidthStretch, 0.95f);
            ImGui.TableSetupColumn("Candidates", ImGuiTableColumnFlags.WidthStretch, 1.05f);
            ImGui.TableNextRow();

            ImGui.TableSetColumnIndex(0);
            this.DrawRoutePlannerZoneSummary(zoneSummaries);

            ImGui.TableSetColumnIndex(1);
            this.DrawRoutePlannerCandidates(candidates);

            ImGui.EndTable();
        }

        ImGui.Spacing();
        this.DrawRoutePlannerLog();
    }

    private void DrawRoutePlannerZoneSummary(IReadOnlyList<RoutePlannerZoneSummary> zoneSummaries)
    {
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Zone summary");
        if (zoneSummaries.Count == 0)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "No visible zones right now.");
            return;
        }

        if (!ImGui.BeginChild("RoutePlannerZoneSummaryChild", new Vector2(0, 340f), true))
        {
            return;
        }

        foreach (var summary in zoneSummaries)
        {
            var isCurrent = string.Equals(this.routePlannerState?.CurrentZoneName, summary.ZoneName, StringComparison.OrdinalIgnoreCase);
            var zoneColor = isCurrent ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.92f, 0.92f, 1f);
            ImGui.TextColored(zoneColor, isCurrent ? $"{summary.ZoneName} (planner current)" : summary.ZoneName);
            ImGui.TextColored(
                GetRoutePlannerScoreColor(summary.ZoneScore),
                $"Score {summary.ZoneScore}  |  Live {summary.LiveFates}/{summary.TotalFates}  |  Boss {summary.BossLive}  |  Bonus {summary.BonusLive}  |  Farm {summary.FarmLive}");
            ImGui.TextColored(
                new Vector4(0.68f, 0.68f, 0.74f, 1f),
                $"Completed {summary.Completed}  |  Manual skips {summary.ManualSkips}");

            if (ImGui.SmallButton($"Set current##RoutePlannerZoneSet_{summary.TerritoryTypeRowId}"))
            {
                this.routePlannerState!.CurrentZoneName = summary.ZoneName;
                this.routePlannerSelectedZoneName = summary.ZoneName;
                this.configuration.PlannerCurrentZoneId = summary.TerritoryTypeRowId.ToString();
                this.configuration.Save();
                this.AddRoutePlannerLog($"Planner zone set to {summary.ZoneName}.");
                this.SaveRoutePlannerState();
            }

            ImGui.Separator();
        }

        ImGui.EndChild();
    }

    private void DrawRoutePlannerCandidates(IReadOnlyList<RoutePlannerCandidate> candidates)
    {
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Global FATE candidates");
        if (candidates.Count == 0)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "No candidates matched the current filters.");
            return;
        }

        if (!ImGui.BeginChild("RoutePlannerCandidatesChild", new Vector2(0, 340f), true))
        {
            return;
        }

        var maxRows = Math.Min(40, candidates.Count);
        for (var index = 0; index < maxRows; index++)
        {
            var candidate = candidates[index];
            var fate = candidate.Fate;
            var zoneName = this.GetZoneName(fate.TerritoryTypeRowId) ?? fate.ZoneName;
            var rowColor = index == 0
                ? new Vector4(0.44f, 0.86f, 0.58f, 1f)
                : new Vector4(0.92f, 0.92f, 0.92f, 1f);
            ImGui.TextColored(rowColor, $"#{index + 1}  {fate.Name}");
            ImGui.TextColored(
                GetRoutePlannerScoreColor(candidate.Score),
                $"{zoneName}  |  score {candidate.Score}  |  {fate.ProgressLabel}  |  {fate.TimeRemainingLabel}  |  {fate.DistanceLabel}");
            ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), candidate.Reason);

            if (ImGui.SmallButton($"Track##RoutePlannerTrack_{fate.Key}_{index}"))
            {
                this.SelectTrackedFate(
                    fate,
                    ActivityJournalOrigin.Manual,
                    "Route planner",
                    "Tracked FATE from redesigned planner");
                this.AddRoutePlannerLog($"Tracked {fate.Name} ({zoneName}).");
                this.SaveRoutePlannerState();
            }

            ImGui.SameLine();
            if (ImGui.SmallButton($"Complete##RoutePlannerComplete_{fate.Key}_{index}"))
            {
                var progress = this.GetOrCreateRoutePlannerZoneProgress(zoneName);
                progress.Completed++;
                progress.LastUpdatedUtc = DateTime.UtcNow;
                this.AddRoutePlannerLog($"Marked completion in {zoneName}: {fate.Name}.");
                this.SaveRoutePlannerState();
            }

            ImGui.SameLine();
            if (ImGui.SmallButton($"Skip##RoutePlannerSkip_{fate.Key}_{index}"))
            {
                var progress = this.GetOrCreateRoutePlannerZoneProgress(zoneName);
                progress.ManualSkips++;
                progress.LastUpdatedUtc = DateTime.UtcNow;
                this.AddRoutePlannerLog($"Skipped {fate.Name} in {zoneName}.");
                this.SaveRoutePlannerState();
            }

            ImGui.SameLine();
            if (candidate.HasMapLink && ImGui.SmallButton($"Map##RoutePlannerMap_{fate.Key}_{index}"))
            {
                var mapLink = new MapLinkPayload(
                    fate.TerritoryTypeRowId,
                    candidate.MapId,
                    candidate.MapCoordinates.X,
                    candidate.MapCoordinates.Y,
                    0f);
                this.gameGui.OpenMapWithMapLink(mapLink);
                this.AddRoutePlannerLog($"Opened map for {fate.Name}.");
                this.SaveRoutePlannerState();
            }

            ImGui.SameLine();
            if (ImGui.SmallButton($"Set zone##RoutePlannerSetZone_{fate.Key}_{index}"))
            {
                this.routePlannerState!.CurrentZoneName = zoneName;
                this.routePlannerSelectedZoneName = zoneName;
                this.configuration.PlannerCurrentZoneId = fate.TerritoryTypeRowId.ToString();
                this.configuration.Save();
                this.AddRoutePlannerLog($"Planner zone set to {zoneName} from candidate.");
                this.SaveRoutePlannerState();
            }

            if (this.routePlannerAutoSyncPlannerZone
                && index == 0
                && !string.Equals(this.routePlannerState?.CurrentZoneName, zoneName, StringComparison.OrdinalIgnoreCase))
            {
                this.routePlannerState!.CurrentZoneName = zoneName;
                this.routePlannerSelectedZoneName = zoneName;
                this.configuration.PlannerCurrentZoneId = fate.TerritoryTypeRowId.ToString();
                this.configuration.Save();
                this.AddRoutePlannerLog($"Auto-synced planner zone to {zoneName}.");
                this.SaveRoutePlannerState();
            }

            ImGui.Separator();
        }

        ImGui.EndChild();
    }

    private void DrawRoutePlannerRoutePlans(IReadOnlyList<RoutePlannerRoutePlan> plans)
    {
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Multi-hop route plans");
        if (plans.Count == 0)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "No viable route chains yet.");
            return;
        }

        if (!ImGui.BeginChild("RoutePlannerRoutePlansChild", new Vector2(0, 240f), true))
        {
            return;
        }

        for (var planIndex = 0; planIndex < plans.Count; planIndex++)
        {
            var plan = plans[planIndex];
            ImGui.TextColored(
                planIndex == 0 ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.92f, 0.92f, 1f),
                $"Route #{planIndex + 1}: {plan.Summary}");

            for (var stepIndex = 0; stepIndex < plan.Steps.Count; stepIndex++)
            {
                var step = plan.Steps[stepIndex];
                var fate = step.Candidate.Fate;
                var zoneName = this.GetZoneName(fate.TerritoryTypeRowId) ?? fate.ZoneName;
                ImGui.TextColored(
                    new Vector4(0.84f, 0.76f, 0.50f, 1f),
                    $"  {stepIndex + 1}. {fate.Name} [{zoneName}] score {step.AdjustedScore} (travel -{step.TravelPenalty}, zone -{step.ZonePenalty}, chain +{step.ChainBonus})");
            }

            var topStep = plan.Steps[0];
            if (ImGui.SmallButton($"Track Route Start##RoutePlannerRouteTrack_{planIndex}"))
            {
                this.SelectTrackedFate(
                    topStep.Candidate.Fate,
                    ActivityJournalOrigin.Manual,
                    "Route planner",
                    "Tracked route-start FATE from multi-hop planner");
                this.AddRoutePlannerLog($"Tracked route #{planIndex + 1} start: {topStep.Candidate.Fate.Name}.");
                this.SaveRoutePlannerState();
            }

            ImGui.SameLine();
            if (ImGui.SmallButton($"Copy Route##RoutePlannerRouteCopy_{planIndex}"))
            {
                var routeText = string.Join(" -> ", plan.Steps.Select(step => step.Candidate.Fate.Name));
                ImGui.SetClipboardText(routeText);
                this.AddRoutePlannerLog($"Copied route #{planIndex + 1}: {routeText}.");
                this.SaveRoutePlannerState();
            }

            ImGui.Separator();
        }

        ImGui.EndChild();
    }

    private void DrawRoutePlannerLog()
    {
        if (this.routePlannerState is null)
        {
            return;
        }

        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Planner log");
        if (!ImGui.BeginChild("RoutePlannerLogChild", new Vector2(0, 180f), true))
        {
            return;
        }

        if (this.routePlannerState.Log.Count == 0)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "No planner actions yet.");
        }
        else
        {
            foreach (var entry in this.routePlannerState.Log)
            {
                ImGui.TextUnformatted(entry);
            }
        }

        ImGui.EndChild();
    }

    private void DrawControlPanelRoutePlannerMini()
    {
        EnsureRoutePlannerLoaded();
        var suggestion = this.GetPlannerSuggestion();
        var candidates = this.BuildRoutePlannerCandidates();
        var top = candidates.FirstOrDefault();
        var routePlans = this.routePlannerEnableMultiHop
            ? this.BuildRoutePlannerRoutePlans(candidates, maxPlans: 1)
            : [];
        var topPlan = routePlans.FirstOrDefault();

        ImGui.Separator();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Route Planner");
        ImGui.TextWrapped(suggestion.text);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), suggestion.hint);

        if (top is not null)
        {
            ImGui.TextColored(
                new Vector4(0.84f, 0.76f, 0.50f, 1f),
                $"Top target: {top.Fate.Name} ({this.GetZoneName(top.Fate.TerritoryTypeRowId) ?? top.Fate.ZoneName})  |  score {top.Score}");
        }
        if (topPlan is not null)
        {
            var routeText = string.Join(" -> ", topPlan.Steps.Select(step => step.Candidate.Fate.Name));
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Best route: {routeText}");
        }

        ImGui.Spacing();
        if (ImGui.SmallButton("Open Planner"))
        {
            this.showRoutePlannerPopup = true;
        }

        ImGui.SameLine();
        if (top is not null && ImGui.SmallButton("Track Top"))
        {
            this.SelectTrackedFate(
                top.Fate,
                ActivityJournalOrigin.Manual,
                "Control panel",
                "Tracked top planner candidate");
            this.AddRoutePlannerLog($"Tracked top candidate from control panel: {top.Fate.Name}.");
            this.SaveRoutePlannerState();
        }

        ImGui.SameLine();
        if (topPlan is not null && ImGui.SmallButton("Track Route"))
        {
            var firstStep = topPlan.Steps[0];
            this.SelectTrackedFate(
                firstStep.Candidate.Fate,
                ActivityJournalOrigin.Manual,
                "Control panel",
                "Tracked top multi-hop route start");
            this.AddRoutePlannerLog($"Tracked top route start from control panel: {firstStep.Candidate.Fate.Name}.");
            this.SaveRoutePlannerState();
        }

        ImGui.SameLine();
        if (ImGui.SmallButton("Sync to Automation"))
        {
            var currentZoneName = this.routePlannerState?.CurrentZoneName;
            if (!string.IsNullOrWhiteSpace(currentZoneName))
            {
                var territoryTypeRowId = this.ResolveTerritoryTypeRowId(currentZoneName);
                if (territoryTypeRowId != 0)
                {
                    this.configuration.PlannerCurrentZoneId = territoryTypeRowId.ToString();
                    this.configuration.Save();
                    this.AddRoutePlannerLog($"Planner zone synced to automation: {currentZoneName}.");
                    this.SaveRoutePlannerState();
                }
            }
        }
    }

    private static Vector4 GetRoutePlannerScoreColor(int score)
        => score >= 420
            ? new Vector4(0.44f, 0.86f, 0.58f, 1f)
            : score >= 300
                ? new Vector4(0.95f, 0.82f, 0.42f, 1f)
                : new Vector4(0.78f, 0.74f, 0.68f, 1f);
}