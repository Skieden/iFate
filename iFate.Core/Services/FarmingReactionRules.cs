namespace iFate.Services;

public enum FarmingReactionCondition { SelfHpBelow, TargetHpBelow, TargetCastingAction, SelfHasStatus, FateElapsed }
public enum FarmingReactionAction { Alert, RotationSolverSpecial }
public sealed class FarmingReactionRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "New reaction";
    public bool Enabled { get; set; }
    public uint JobId { get; set; }
    public uint FateId { get; set; }
    public FarmingReactionCondition Condition { get; set; }
    public uint Value { get; set; } = 30;
    public FarmingReactionAction Action { get; set; }
    public string Special { get; set; } = "DefenseSingle";
    public int DurationSeconds { get; set; } = 3;
    public int CooldownSeconds { get; set; } = 30;
}
public sealed record FarmingReactionContext(uint JobId, uint FateId, float SelfHp, float? TargetHp,
    uint CastingAction, IReadOnlySet<uint> SelfStatuses, double FateElapsedSeconds);
public static class FarmingReactionPolicy
{
    public static bool Matches(FarmingReactionRule rule, FarmingReactionContext context)
    {
        if (!rule.Enabled || rule.JobId != 0 && rule.JobId != context.JobId
            || rule.FateId != 0 && rule.FateId != context.FateId) return false;
        return rule.Condition switch
        {
            FarmingReactionCondition.SelfHpBelow => float.IsFinite(context.SelfHp) && context.SelfHp * 100 <= Math.Clamp(rule.Value, 1u, 100u),
            FarmingReactionCondition.TargetHpBelow => context.TargetHp is { } hp && float.IsFinite(hp) && hp * 100 <= Math.Clamp(rule.Value, 1u, 100u),
            FarmingReactionCondition.TargetCastingAction => rule.Value != 0 && rule.Value == context.CastingAction,
            FarmingReactionCondition.SelfHasStatus => rule.Value != 0 && context.SelfStatuses.Contains(rule.Value),
            FarmingReactionCondition.FateElapsed => context.FateElapsedSeconds >= rule.Value && context.FateElapsedSeconds < rule.Value + 5,
            _ => false,
        };
    }
}
public sealed partial class FarmingRunSettings
{
    public bool ReactionRulesEnabled { get; set; }
    public List<FarmingReactionRule> ReactionRules { get; set; } = [];
}
