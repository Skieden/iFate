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
    private readonly Dictionary<uint, Vector2> aetheryteWorldPositions = [];

    private bool TryGetAetheryteWorldPosition(Aetheryte aetheryte, out Vector2 position)
    {
        if (this.aetheryteWorldPositions.TryGetValue(aetheryte.RowId, out position)) return true;
        if (aetheryte.Map.ValueNullable is not { SizeFactor: > 0 } map
            || !this.dataManager.GetSubrowExcelSheet<MapMarker>().TryGetRow(map.MapMarkerRange, out var markers)) return false;
        foreach (var marker in markers)
        {
            if (marker.DataType != 3 || marker.DataKey.RowId != aetheryte.RowId) continue;
            if (!AetheryteMapPosition.TryFromMarker(marker.X, marker.Y, map.SizeFactor, map.OffsetX, map.OffsetY, out position)) return false;
            this.aetheryteWorldPositions[aetheryte.RowId] = position;
            return true;
        }
        return false;
    }
    internal bool TryBuildMapLink(FateViewModel fate, out uint mapId, out Vector2 mapCoordinates, out MapLinkPayload mapLink)
        => this.Sightings.TryBuildMapLink(fate.TerritoryTypeRowId, fate.Position, out mapId, out mapCoordinates, out mapLink);

    private IEnumerable<AetheryteRouteHint> EnumerateAetheryteHints(uint territoryTypeRowId)
    {
        var aetheryteSheet = this.dataManager.GetExcelSheet<Aetheryte>();
        var placeNameSheet = this.dataManager.GetExcelSheet<PlaceName>();
        if (aetheryteSheet is null || placeNameSheet is null)
        {
            yield break;
        }

        foreach (var entry in this.aetheryteList)
        {
            if (entry.TerritoryId != territoryTypeRowId
                || entry.AetheryteData.RowId == 0
                || entry.IsApartment
                || entry.IsSharedHouse
                || entry.SubIndex != 0)
            {
                continue;
            }

            if (aetheryteSheet.GetRowOrDefault(entry.AetheryteData.RowId) is not { } aetheryte || !aetheryte.IsAetheryte)
            {
                continue;
            }

            var name = placeNameSheet.GetRowOrDefault(aetheryte.PlaceName.RowId)?.Name.ToString()
                ?? $"Aetheryte {entry.AetheryteId}";
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            if (!this.TryGetAetheryteWorldPosition(aetheryte, out var aetheryteWorld)) continue;
            yield return new AetheryteRouteHint(
                entry.AetheryteId,
                territoryTypeRowId,
                name,
                aetheryteWorld,
                0f,
                entry.GilCost,
                entry.IsFavourite,
                $"/teleport \"{name.Replace("\"", string.Empty)}\"");
        }
    }

    internal AetheryteRouteHint? GetNearestAetheryteHint(FateViewModel fate)
        => this.GetNearestAetheryteHint(fate.TerritoryTypeRowId, fate.Position);

    internal AetheryteRouteHint? GetNearestAetheryteHint(uint territoryTypeRowId, Vector3 destination)
    {
        var destinationWorld = new Vector2(destination.X, destination.Z);
        AetheryteRouteHint? best = null;

        foreach (var hint in this.EnumerateAetheryteHints(territoryTypeRowId))
        {
            var candidate = hint with { WorldDistance = Vector2.Distance(destinationWorld, hint.WorldPosition) };

            if (best is null
                || candidate.WorldDistance < best.WorldDistance
                || (Math.Abs(candidate.WorldDistance - best.WorldDistance) < 0.5f && candidate.GilCost < best.GilCost)
                || (Math.Abs(candidate.WorldDistance - best.WorldDistance) < 0.5f && candidate.GilCost == best.GilCost && candidate.IsFavourite && !best.IsFavourite))
            {
                best = candidate;
            }
        }

        return best;
    }

    private string BuildRouteSummary(FateViewModel fate)
    {
        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer is null)
        {
            return "Location details are waiting for your local player position.";
        }

        var heading = GetDirectionLabel(localPlayer.Position, fate.Position);
        var nearestAetheryte = this.GetNearestAetheryteHint(fate);
        var routePlan = this.AssessRouteStartPlan(fate);
        if (routePlan.Mode == MovementAutomationService.RouteStartMode.Unreachable)
        {
            return $"Field note: the FATE is {heading} and about {fate.Distance:0}y away, but it is in another territory and no unlocked aetheryte was found there for automatic routing.";
        }

        if (routePlan.Mode == MovementAutomationService.RouteStartMode.TeleportRequired && nearestAetheryte is not null)
        {
            return $"Field note: the FATE is {heading} and about {fate.Distance:0}y away. Best route is to teleport to {nearestAetheryte.Name} first, then move roughly {routePlan.TeleportDistance:0}y to the FATE.";
        }

        if (routePlan.Mode == MovementAutomationService.RouteStartMode.TeleportPreferred && nearestAetheryte is not null)
        {
            return $"Field note: the FATE is {heading} and about {fate.Distance:0}y away. Route will prefer a teleport to {nearestAetheryte.Name}; that trims the remaining run to about {routePlan.TeleportDistance:0}y.";
        }

        if (nearestAetheryte is null)
        {
            return $"Field note: the FATE is {heading} and about {fate.Distance:0}y away, with the engagement window currently at {fate.ProgressLabel}.";
        }

        return $"Field note: the FATE is {heading} and about {fate.Distance:0}y away. Nearest unlocked aetheryte is {nearestAetheryte.Name}, roughly {nearestAetheryte.WorldDistance:0}y from the FATE for {nearestAetheryte.GilCost} gil.";
    }

    private static string BuildManualPinCode(FateViewModel fate)
        => $"Manual pin: T{fate.TerritoryTypeRowId}  |  X {fate.Position.X:0.0}  Z {fate.Position.Z:0.0}";

    private string BuildEngageSummary(FateViewModel fate)
    {
        if (fate.TimeRemainingSeconds <= 90)
        {
            return "Last-call window: move immediately if you want credit before it collapses.";
        }

        if (fate.ProgressRatio <= 0.20f)
        {
            return "Fresh window: ideal if you want full contribution and a cleaner entry into the pull.";
        }

        if (fate.ProgressRatio >= 0.85f)
        {
            return "Late-stage window: still worth pushing if you are already close, but expect a short finish.";
        }

        if (fate.HasBonus)
        {
            return "Bonus window: strong pick for shared farming or a quick zone sweep.";
        }

        return this.BuildPartyPlan(fate);
    }

    private string BuildPartyPlan(FateViewModel fate)
    {
        var partySize = this.GetPartySize();
        if (!this.configuration.EnablePartyAwareRouting || partySize <= 1)
        {
            return "Party plan: solo weighting is active, so proximity and timer pressure are leading the route.";
        }

        if (partySize >= 6)
        {
            return fate.IsLikelyBoss || fate.HasBonus
                ? $"Party plan: group size {partySize} can hard-pivot into this pull for fast clear speed."
                : $"Party plan: group size {partySize} may clear this quickly, but bonus or boss windows still deserve first call if they appear nearby.";
        }

        return fate.IsFarmPriority
            ? $"Party plan: group size {partySize} fits a tidy farm lane here, especially if you want steady contribution over brute-force speed."
            : $"Party plan: group size {partySize} keeps this viable, but the route still values cleaner bonus and boss opportunities above it.";
    }

    private string BuildZoneTrendLabel(ZoneSnapshot snapshot)
    {
        var averageLive = ComputeAverage(snapshot.TotalLiveFatesObserved, snapshot.ObservationCount);
        var highUrgencyRatio = ComputeRatio(snapshot.HighUrgencyObservations, snapshot.ObservationCount);
        var farmRatio = ComputeRatio(snapshot.FarmPriorityObservations, snapshot.ObservationCount);

        if (highUrgencyRatio >= 1.5f)
        {
            return "Trend: surging, with frequent hot or last-call windows.";
        }

        if (farmRatio >= 1.5f)
        {
            return "Trend: farm-rich, with repeated stable routing opportunities.";
        }

        if (averageLive >= 3.0f)
        {
            return "Trend: busy zone, with steady multi-FATE activity.";
        }

        return "Trend: calm zone, better suited to selective routing than constant chaining.";
    }
    private static string BuildShortReason(FateViewModel fate)
    {
        if (fate.HasBonus)
        {
            return "bonus lane";
        }

        if (fate.IsLikelyBoss)
        {
            return "boss-style pull";
        }

        if (fate.IsNearest)
        {
            return "closest live target";
        }

        if (fate.TimeRemainingSeconds <= 120)
        {
            return "short timer";
        }

        return "solid farm window";
    }

    private static Vector4 GetFateTypeColor(FateBehaviorType behavior)
        => behavior switch
        {
            FateBehaviorType.BossCombat => new Vector4(0.98f, 0.56f, 0.42f, 1f),
            FateBehaviorType.DefenseObjective => new Vector4(0.95f, 0.82f, 0.42f, 1f),
            FateBehaviorType.EscortObjective => new Vector4(0.62f, 0.82f, 0.98f, 1f),
            FateBehaviorType.InteractionObjective => new Vector4(0.70f, 0.92f, 0.70f, 1f),
            FateBehaviorType.CollectionObjective => new Vector4(0.82f, 0.70f, 0.96f, 1f),
            _ => new Vector4(0.76f, 0.76f, 0.82f, 1f),
        };

    private static string BuildTagLine(FateViewModel fate)
    {
        List<string> tags = [];
        if (fate.IsNearest)
        {
            tags.Add("Nearest");
        }

        if (fate.HasBonus)
        {
            tags.Add("Bonus");
        }

        if (fate.IsLikelyBoss)
        {
            tags.Add("Likely boss");
        }

        if (fate.IsFarmPriority)
        {
            tags.Add("Farm priority");
        }

        return string.Join("  |  ", tags);
    }

    private static string FormatSeenAgo(DateTime lastSeenUtc)
    {
        var span = DateTime.UtcNow - lastSeenUtc;
        if (span.TotalMinutes < 1)
        {
            return "just now";
        }

        if (span.TotalHours < 1)
        {
            return $"{Math.Max(1, (int)span.TotalMinutes)}m ago";
        }

        return $"{Math.Max(1, (int)span.TotalHours)}h ago";
    }

    internal int GetPartySize()
    {
        var count = 0;
        foreach (var member in this.partyList)
        {
            if (member.GameObject is not null)
            {
                count++;
            }
        }

        return Math.Max(1, count);
    }

    internal bool IsFateEligibleForPlayerLevel(FateViewModel fate, int playerLevel)
    {
        if (fate.MinLevel <= 0)
        {
            return true;
        }

        return playerLevel >= fate.MinLevel;
    }
}
