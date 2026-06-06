using System.Numerics;
using static iFate.Windows.FateDisplayHelpers;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private readonly FateModuleManager fateModuleManager = FateModuleManager.CreateDefault();

    internal FateModuleResolution ResolveFateModule(FateViewModel fate)
        => this.ResolveStableFateModule(fate.TerritoryTypeRowId, fate.Name, fate.IsLikelyBoss);

    internal FateModuleResolution ResolveFateModule(string fateKey, string fateName, uint territoryTypeRowId, Vector3 destination)
    {
        var visible = this.visibleFates.FirstOrDefault(fate => fate.Key == fateKey);
        if (visible is not null)
        {
            return this.ResolveFateModule(visible);
        }

        return this.ResolveStableFateModule(territoryTypeRowId, fateName, IsLikelyBossFate(fateName));
    }

    private FateModuleResolution ResolveStableFateModule(uint territoryTypeRowId, string fateName, bool isLikelyBoss)
    {
        var cacheKey = BuildStableFateModuleCacheKey(territoryTypeRowId, fateName, isLikelyBoss);
        if (this.stableFateModuleResolutionCache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        var resolution = this.fateModuleManager.Resolve(new FateModuleContext(
            cacheKey,
            territoryTypeRowId,
            fateName,
            this.TokenizeFateName(fateName),
            Vector3.Zero,
            0f,
            0f,
            0,
            false,
            isLikelyBoss,
            false));
        this.stableFateModuleResolutionCache[cacheKey] = resolution;
        return resolution;
    }

    private static string BuildStableFateModuleCacheKey(uint territoryTypeRowId, string fateName, bool isLikelyBoss)
        => $"{territoryTypeRowId}:{(isLikelyBoss ? 1 : 0)}:{fateName.Trim().ToLowerInvariant()}";

    private string BuildArrivalAutomationSummary()
    {
        var parts = new List<string>();

        if (this.configuration.AutoAcceptFateDialogs)
        {
            parts.Add("prompt handling on");
        }

        if (this.configuration.AutoInteractFateTargets)
        {
            parts.Add($"NPC/object engine: {GetNpcFateActionEngineDisplayName(this.configuration.NpcFateActionEngine).ToLowerInvariant()}");
        }

        if (this.configuration.AutoLevelSyncAtFates)
        {
            parts.Add("level sync on");
        }

        if (parts.Count == 0)
        {
            return $"Arrival automation is limited to routing only. {this.BuildCombatEngineSummary()}";
        }

        return $"Arrival automation: {string.Join(" | ", parts)}. {this.BuildCombatEngineSummary()}";
    }

    internal bool ShouldPreferNpcInteraction(string fateKey, string fateName, uint territoryTypeRowId, Vector3 destination)
        => this.ResolveFateModule(fateKey, fateName, territoryTypeRowId, destination).Hints.PreferNpcInteraction;

    private static string GetNpcFateActionEngineDisplayName(NpcFateActionEngineKind engine)
        => engine switch
        {
            NpcFateActionEngineKind.NearbyOnly => "Nearby only",
            NpcFateActionEngineKind.LocateWalkInteract => "Locate, walk, and interact",
            _ => "Manual",
        };

    private FateModuleContext BuildFateModuleContext(
        string fateKey,
        uint territoryTypeRowId,
        string fateName,
        Vector3 destination,
        float distance,
        float progressPercent,
        long timeRemainingSeconds,
        bool hasBonus,
        bool isLikelyBoss,
        bool isFarmPriority)
        => new(
            fateKey,
            territoryTypeRowId,
            fateName,
            TokenizeFateName(fateName),
            destination,
            distance,
            progressPercent,
            timeRemainingSeconds,
            hasBonus,
            isLikelyBoss,
            isFarmPriority);

    private IReadOnlyList<string> TokenizeFateName(string fateName)
    {
        if (string.IsNullOrWhiteSpace(fateName))
        {
            return Array.Empty<string>();
        }

        if (this.fateNameTokenCache.TryGetValue(fateName, out var cached))
        {
            return cached;
        }

        var tokens = FateConstants.InteractionKeywordRegex
            .Matches(fateName)
            .Select(match => match.Value.ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        this.fateNameTokenCache[fateName] = tokens;
        return tokens;
    }
}
