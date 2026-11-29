using iFate.Services;
using Xunit;

public sealed class BossObjectiveMetadataTests
{
    [Fact] public void FeatheryDustupBossIconIsRecognizedWithoutBossWordsInItsName()
    {
        // Game Fate rows 1929 (Feathery Dustup) and 1925 (Tegu or Not Tegu).
        Assert.True(FateDisplayMath.IsBossObjectiveIcon(60722));
        Assert.False(FateDisplayMath.IsBossObjectiveIcon(60721));
        Assert.False(FateDisplayMath.IsBossObjectiveIcon(0));
    }

    [Fact] public void BossClassificationSurvivesDefensivePlanning()
    {
        var context = new JobCombatContext(19, "PLD", 95, JobCombatRole.Tank, true, true, 1, 1, false, true,
            .9f, .9f, 0, true, false, 0);
        var plan = JobCombatPlanner.Plan(context);
        Assert.Equal(JobCombatPattern.Boss, plan.Pattern);
        Assert.Equal("DefenseSingle", plan.SpecialCommand);
    }
}
