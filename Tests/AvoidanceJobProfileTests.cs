using iFate.Services.Combat;
using Xunit;

namespace iFate.Tests;

public sealed class AvoidanceJobProfileTests
{
    [Theory]
    [InlineData(19u, "GLA/PLD")]
    [InlineData(21u, "MRD/WAR")]
    [InlineData(32u, "DRK")]
    [InlineData(37u, "GNB")]
    [InlineData(24u, "CNJ/WHM")]
    [InlineData(28u, "SCH")]
    [InlineData(33u, "AST")]
    [InlineData(40u, "SGE")]
    [InlineData(20u, "PGL/MNK")]
    [InlineData(22u, "DRG")]
    [InlineData(30u, "NIN")]
    [InlineData(34u, "SAM")]
    [InlineData(39u, "RPR")]
    [InlineData(41u, "VPR")]
    [InlineData(23u, "ARC/BRD")]
    [InlineData(31u, "MCH")]
    [InlineData(38u, "DNC")]
    [InlineData(25u, "THM/BLM")]
    [InlineData(27u, "SMN")]
    [InlineData(35u, "RDM")]
    [InlineData(42u, "PCT")]
    [InlineData(1u, "GLA/PLD")]
    [InlineData(2u, "PGL/MNK")]
    [InlineData(3u, "MRD/WAR")]
    [InlineData(4u, "DRG")]
    [InlineData(5u, "ARC/BRD")]
    [InlineData(6u, "CNJ/WHM")]
    [InlineData(7u, "THM/BLM")]
    [InlineData(26u, "SMN")]
    [InlineData(29u, "NIN")]
    public void AvoidanceUsesTheCurrentJobOrBaseClassProfile(uint job, string expected)
        => Assert.Equal(expected, new HumanizedAvoidanceEngine().GetJobProfile(job).Name);
}
