using System.Numerics;

namespace iFate;

internal enum FateBehaviorType
{
    GenericCombat,
    BossCombat,
    DefenseObjective,
    EscortObjective,
    InteractionObjective,
    CollectionObjective,
}

internal sealed record FateModuleContext(
    string FateKey,
    uint TerritoryTypeRowId,
    string Name,
    IReadOnlyList<string> NameTokens,
    Vector3 Position,
    float Distance,
    float ProgressPercent,
    long TimeRemainingSeconds,
    bool HasBonus,
    bool IsLikelyBoss,
    bool IsFarmPriority);

internal sealed record FateModuleHints(
    FateBehaviorType Behavior,
    string Summary,
    bool PreferNpcInteraction,
    bool PreferItemInteraction,
    bool PreferAutomaticLevelSync);

internal sealed record FateModuleResolution(string ModuleId, string DisplayName, FateModuleHints Hints, string MatchSource);

internal sealed record FateModuleDefinition(string ModuleId, string DisplayName, FateModuleHints Hints);

internal sealed record FateModuleRule(
    string ModuleId,
    int Priority,
    string MatchSource,
    string? ExactName = null,
    IReadOnlyList<string>? ContainsAnyTokens = null,
    IReadOnlyList<string>? ContainsAllTokens = null,
    bool MatchBossFlag = false,
    IReadOnlySet<uint>? TerritoryTypeRowIds = null)
{
    public bool Matches(FateModuleContext context)
    {
        if (this.TerritoryTypeRowIds is not null && this.TerritoryTypeRowIds.Count > 0 && !this.TerritoryTypeRowIds.Contains(context.TerritoryTypeRowId))
        {
            return false;
        }

        var matched = false;
        if (!string.IsNullOrWhiteSpace(this.ExactName))
        {
            if (!string.Equals(context.Name, this.ExactName, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            matched = true;
        }

        if (this.MatchBossFlag)
        {
            if (!context.IsLikelyBoss)
            {
                return false;
            }

            matched = true;
        }

        if (this.ContainsAllTokens is { Count: > 0 })
        {
            if (!this.ContainsAllTokens.All(token => context.NameTokens.Contains(token, StringComparer.OrdinalIgnoreCase)))
            {
                return false;
            }

            matched = true;
        }

        if (this.ContainsAnyTokens is { Count: > 0 })
        {
            if (!this.ContainsAnyTokens.Any(token => context.NameTokens.Contains(token, StringComparer.OrdinalIgnoreCase)))
            {
                return false;
            }

            matched = true;
        }

        return matched;
    }
}

internal sealed class FateModuleManager
{
    private readonly IReadOnlyDictionary<string, FateModuleDefinition> definitions;
    private readonly IReadOnlyList<FateModuleRule> rules;

    public FateModuleManager(IEnumerable<FateModuleDefinition> definitions, IEnumerable<FateModuleRule> rules)
    {
        this.definitions = definitions.ToDictionary(definition => definition.ModuleId, StringComparer.OrdinalIgnoreCase);
        this.rules = rules.OrderByDescending(rule => rule.Priority).ToArray();
    }

    public static FateModuleManager CreateDefault()
        => new(CreateDefaultDefinitions(), CreateDefaultRules());

    public FateModuleResolution Resolve(FateModuleContext context)
    {
        foreach (var rule in this.rules)
        {
            if (!rule.Matches(context) || !this.definitions.TryGetValue(rule.ModuleId, out var definition))
            {
                continue;
            }

            return new FateModuleResolution(
                definition.ModuleId,
                definition.DisplayName,
                definition.Hints,
                rule.MatchSource);
        }

        var fallback = this.definitions["generic-combat"];
        return new FateModuleResolution(fallback.ModuleId, fallback.DisplayName, fallback.Hints, "fallback/generic-combat");
    }

    private static IReadOnlyList<FateModuleDefinition> CreateDefaultDefinitions()
        =>
        [
            new FateModuleDefinition(
                "boss-combat",
                "Boss Combat",
                new FateModuleHints(
                    FateBehaviorType.BossCombat,
                    "Combat-first boss FATE. Resolve join and sync prompts quickly, then be ready to stay anchored on a single durable target.",
                    false,
                    false,
                    true)),
            new FateModuleDefinition(
                "defense-objective",
                "Defense Objective",
                new FateModuleHints(
                    FateBehaviorType.DefenseObjective,
                    "Defense-style FATE. Expect anchored combat around a fixed point or protected NPC rather than free movement across the zone.",
                    false,
                    false,
                    true)),
            new FateModuleDefinition(
                "escort-objective",
                "Escort Objective",
                new FateModuleHints(
                    FateBehaviorType.EscortObjective,
                    "Escort-style FATE. Prioritize the initial NPC interaction and expect the objective to move after the first prompt.",
                    true,
                    false,
                    true)),
            new FateModuleDefinition(
                "interaction-objective",
                "Interaction-heavy FATE",
                new FateModuleHints(
                    FateBehaviorType.InteractionObjective,
                    "Interaction-heavy FATE. Favor nearby NPC or object interaction before waiting on follow-up prompts or manual combat.",
                    true,
                    false,
                    true)),
            new FateModuleDefinition(
                "collection-objective",
                "Collection Objective",
                new FateModuleHints(
                    FateBehaviorType.CollectionObjective,
                    "Collection-style FATE. Expect repeated object or pickup interactions before the encounter fully resolves.",
                    true,
                    true,
                    true)),
            new FateModuleDefinition(
                "generic-combat",
                "Generic Combat",
                new FateModuleHints(
                    FateBehaviorType.GenericCombat,
                    "Standard combat FATE. Use the normal arrival flow: teleport or route in, sync, accept prompts, and be ready to engage manually.",
                    false,
                    false,
                    true)),
        ];

    private static IReadOnlyList<FateModuleRule> CreateDefaultRules()
        =>
        [
            new FateModuleRule("boss-combat", 1000, "family/boss-flag", MatchBossFlag: true),
            new FateModuleRule("defense-objective", 950, "exact/behind-anemone-lines", ExactName: "Behind Anemone Lines"),
            new FateModuleRule("escort-objective", 900, "family/escort", ContainsAnyTokens: ["escort", "accompany", "guide", "rescue"]),
            new FateModuleRule("collection-objective", 800, "family/collection", ContainsAnyTokens: ["collect", "gather", "recover", "salvage", "fetch", "harvest", "deliver", "stores"]),
            new FateModuleRule("interaction-objective", 700, "family/interaction", ContainsAnyTokens: ["speak", "inspect", "investigate", "activate", "repair", "search"]),
            new FateModuleRule("defense-objective", 600, "family/defense", ContainsAnyTokens: ["defend", "hold", "repel", "secure", "guard", "ward"]),
            new FateModuleRule("generic-combat", 10, "family/combat-fallback", ContainsAnyTokens: ["battle", "hunt", "strike", "slay", "stop", "crush", "clear", "talk"]),
        ];
}
