using System.Collections.Generic;
using iFate.Services;
using Xunit;

namespace iFate.Tests
{
    public class LeveAutomationHelperTests
    {
        [Fact]
        public void GetPreferredMappedQuestId_RespectsPreference()
        {
            var mapping = new Dictionary<string, int?> { ["pk"] = 42 };
            Assert.Null(LeveAutomationHelper.GetPreferredMappedQuestId(false, mapping, "pk"));
            Assert.Equal(42, LeveAutomationHelper.GetPreferredMappedQuestId(true, mapping, "pk"));
        }

        [Fact]
        public void GetPreferredMappedQuestId_ReturnsNull_WhenMappingMissingOrInvalid()
        {
            var mapping = new Dictionary<string, int?> { ["pk"] = null };
            Assert.Null(LeveAutomationHelper.GetPreferredMappedQuestId(true, mapping, "pk"));
            Assert.Null(LeveAutomationHelper.GetPreferredMappedQuestId(true, mapping, "missing"));
        }
    }
}
