using iFate.Services;
using Xunit;
namespace iFate.Core.Tests;
public class MonkPullTests
{
    [Theory]
    [InlineData(20u, false, false, false, true, true)]
    [InlineData(2u, false, false, false, true, true)]
    [InlineData(19u, false, false, false, true, false)]
    [InlineData(20u, true, false, false, true, false)]
    [InlineData(20u, false, true, false, true, false)]
    [InlineData(20u, false, false, true, true, false)]
    [InlineData(20u, false, false, false, false, false)]
    public void PullOnlyStartsForSelectedIdleMonk(uint job, bool combat, bool dialog, bool casting, bool selected, bool expected)
        => Assert.Equal(expected, CombatHoldPolicy.ShouldStartMonkPull(job, combat, dialog, casting, selected));
}
