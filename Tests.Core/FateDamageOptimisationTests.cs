using iFate.Services;
using Xunit;

public sealed class FateDamageOptimisationTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 9, 0, 0, DateTimeKind.Utc);
    private static JobCombatContext Context => new(31, "MCH", 82, JobCombatRole.Ranged, true, true, 1, 1, false, false,
        1, 1, 0, false, false, 0, OptimizeClearSpeed: true);
    [Fact] public void ForlornGetsBurstButEmergencyAndPartySurvivalRemainFirst()
    {
        Assert.Equal("Burst", JobCombatPlanner.Plan(Context with { PriorityTarget = true }).SpecialCommand);
        Assert.Equal("HealSingle", JobCombatPlanner.Plan(Context with { PriorityTarget = true, SelfHp = .2f }).SpecialCommand);
        Assert.Equal("HealArea", JobCombatPlanner.Plan(Context with { PriorityTarget = true, Role = JobCombatRole.Healer, LowPartyMembers = 2 }).SpecialCommand);
    }
    [Fact] public void SustainedSingleTargetGetsBurstAndDyingTargetKeepsCooldowns()
    {
        Assert.Equal("Burst", JobCombatPlanner.Plan(Context with { EstimatedSecondsToDie = 20 }).SpecialCommand);
        Assert.Null(JobCombatPlanner.Plan(Context with { EstimatedSecondsToDie = 2 }).SpecialCommand);
        Assert.Null(JobCombatPlanner.Plan(Context with { PriorityTarget = true, EstimatedSecondsToDie = 2 }).SpecialCommand);
        Assert.Null(JobCombatPlanner.Plan(Context).SpecialCommand);
    }
    [Fact] public void OrdinaryGatheringHoldsBurstAndForlornOverridesGathering()
    {
        Assert.Null(JobCombatPlanner.Plan(Context with { Gathering = true, NearbyTargets = 5 }).SpecialCommand);
        Assert.Equal("Burst", JobCombatPlanner.Plan(Context with { Gathering = true, PriorityTarget = true }).SpecialCommand);
    }
    [Fact] public void HealthTrendUsesObservedDamageAndResetsOnTargetSwitchHealingOrObservationGap()
    {
        var life = new TargetLifeEstimate();
        Assert.True(float.IsPositiveInfinity(life.Observe(1, 1000, Now)));
        Assert.Equal(9, life.Observe(1, 900, Now.AddSeconds(1)), 3);
        Assert.True(float.IsPositiveInfinity(life.Observe(2, 900, Now.AddSeconds(2))));
        Assert.True(float.IsPositiveInfinity(life.Observe(2, 1000, Now.AddSeconds(3))));
        Assert.True(float.IsPositiveInfinity(life.Observe(2, 500, Now.AddSeconds(9))));
        Assert.Equal(0, life.Observe(2, 0, Now.AddSeconds(10)));
    }
    [Fact] public void BossModUsesBeneficialAoeAndAutomaticBuffsAfterGathering()
    {
        var gathering = BossModDamagePolicy.Plan(31, true, true, false);
        Assert.Contains(gathering, s => s.Track == "Buffs" && s.Option == "Delay");
        var held = BossModDamagePolicy.Plan(31, true, false, false);
        Assert.Contains(held, s => s.Track == "Buffs" && s.Option == "Automatic");
        Assert.Contains(held, s => s.Track == "AOE" && s.Option == "AOE");
        Assert.Contains(held, s => s.Track == "Targeting" && s.Option == "AutoPrimary");
        Assert.DoesNotContain(held, s => s.Option == "ForceAOE");
        Assert.Contains(BossModDamagePolicy.Plan(21, true, false, false), s => s.Track == "AOE" && s.Option == "AutoFinishCombo");
    }
    [Fact] public void ForlornKeepsManualPriorityAndNeverDelaysBuffsForOrdinaryGathering()
    {
        var priority = BossModDamagePolicy.Plan(20, true, true, true);
        Assert.Contains(priority, s => s.Track == "Targeting" && s.Option == "Manual");
        Assert.Equal(3, priority.Count(s => s.Track is "RoF" or "BH" or "RoW" && s.Option == "Automatic"));
        Assert.Empty(BossModDamagePolicy.Plan(31, false, false, false));
        Assert.DoesNotContain(BossModDamagePolicy.Plan(31, false, false, true), s => s.Track == "Buffs");
    }
}
