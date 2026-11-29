using iFate.Services;
using Xunit;

public sealed class JobCombatPlannerTests
{
    private static JobCombatContext Context(JobCombatRole role = JobCombatRole.Tank)
        => new(19, "PLD", 94, role, true, true, 5, 5, false, false, 1, 1, 0, false, false, 0);

    [Fact] public void TankIncomingCastTakesPriorityOverPackBurst()
    {
        var intent = JobCombatPlanner.Plan(Context() with { IncomingSingleCast = true });
        Assert.Equal("DefenseSingle", intent.SpecialCommand);
        Assert.True(intent.Priority > JobCombatPlanner.Plan(Context()).Priority);
    }
    [Fact] public void RapidTankDamageTriggersProactiveMitigationBeforeCriticalHp()
        => Assert.Equal("DefenseSingle", JobCombatPlanner.Plan(Context() with { HpLossPerSecond = .15f, SelfHp = .9f }).SpecialCommand);

    [Fact] public void CriticalRecoveryOverridesBossBurst()
    {
        var intent = JobCombatPlanner.Plan(Context(JobCombatRole.Melee) with { SelfHp = .2f, Boss = true });
        Assert.Equal(JobCombatPattern.Emergency, intent.Pattern); Assert.Equal("HealSingle", intent.SpecialCommand);
    }
    [Fact] public void HealerPrioritizesGroupRecoveryAndSinglePatient()
    {
        Assert.Equal("HealArea", JobCombatPlanner.Plan(Context(JobCombatRole.Healer) with { LowPartyMembers = 3 }).SpecialCommand);
        Assert.Equal("HealSingle", JobCombatPlanner.Plan(Context(JobCombatRole.Healer) with { LowPartyMembers = 1 }).SpecialCommand);
    }
    [Fact] public void GatheringDoesNotSpendBurstBeforePackSettles()
    {
        var intent = JobCombatPlanner.Plan(Context() with { Gathering = true, EngagedMobs = 4 });
        Assert.Equal(JobCombatPattern.Gathering, intent.Pattern); Assert.Null(intent.SpecialCommand);
    }
    [Fact] public void AreaDamageRequestsRoleAppropriateAreaDefense()
        => Assert.Equal("DefenseArea", JobCombatPlanner.Plan(Context(JobCombatRole.Ranged) with { IncomingAreaCast = true }).SpecialCommand);

    [Fact] public void SingleTargetAndDyingTrashDoNotForceBurst()
    {
        var intent = JobCombatPlanner.Plan(Context(JobCombatRole.Melee) with { NearbyTargets = 1, EngagedMobs = 1 });
        Assert.Equal(JobCombatPattern.SingleTarget, intent.Pattern); Assert.Null(intent.SpecialCommand);
        Assert.Null(JobCombatPlanner.Plan(Context() with { TargetHp = .1f }).SpecialCommand);
    }
    [Fact] public void JobMetadataAllowsNewJobsWithoutHardCodedJobIdLists()
    {
        var intent = JobCombatPlanner.Plan(Context(JobCombatRole.Melee) with { JobId = 43, JobName = "BST", NearbyTargets = 1 });
        Assert.Equal(JobCombatPattern.SingleTarget, intent.Pattern);
    }
    [Fact] public void CraftingAndOutOfCombatNeverRequestBattleActions()
    {
        Assert.Null(JobCombatPlanner.Plan(Context(JobCombatRole.NonCombat)).SpecialCommand);
        Assert.Null(JobCombatPlanner.Plan(Context() with { InCombat = false }).SpecialCommand);
        Assert.Null(JobCombatPlanner.Plan(Context() with { HasTarget = false }).SpecialCommand);
    }
    [Fact] public void DefensiveWindowCannotBeOverwrittenByBurstButEmergencyCanPreempt()
    {
        var gate = new JobCombatRequestGate(); gate.ForJob(19); var now = DateTime.UtcNow;
        var defense = JobCombatPlanner.Plan(Context() with { IncomingSingleCast = true });
        Assert.True(gate.CanRequest(defense, now)); gate.Accepted(defense, now);
        Assert.False(gate.CanRequest(JobCombatPlanner.Plan(Context()), now.AddSeconds(1)));
        var emergency = JobCombatPlanner.Plan(Context() with { SelfHp = .1f });
        Assert.True(gate.CanRequest(emergency, now.AddSeconds(1)));
        Assert.False(gate.CanRequest(defense, now.AddSeconds(4)));
        Assert.True(gate.CanRequest(defense, now.AddSeconds(9)));
    }
    [Fact] public void JobSwitchClearsPreviousJobsRequestCooldowns()
    {
        var gate = new JobCombatRequestGate(); var now = DateTime.UtcNow; gate.ForJob(19);
        var burst = JobCombatPlanner.Plan(Context()); gate.Accepted(burst, now);
        Assert.False(gate.CanRequest(burst, now.AddSeconds(10)));
        gate.ForJob(41); Assert.True(gate.CanRequest(burst, now.AddSeconds(10)));
    }
}
