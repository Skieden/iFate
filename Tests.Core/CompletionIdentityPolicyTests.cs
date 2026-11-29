using iFate.Services;
using Xunit;
public sealed class CompletionIdentityPolicyTests
{
    [Fact] public void UsesRecordedTerritoryBeforeLegacyKey() => Assert.Equal(1186u,CompletionIdentityPolicy.ResolveTerritory(1186,"1188:fate:1938"));
    [Fact] public void ReadsStableAndLegacyTerritoryPrefixes()
    {
        Assert.Equal(1188u,CompletionIdentityPolicy.ResolveTerritory(0,"1188:fate:1938"));
        Assert.Equal(148u,CompletionIdentityPolicy.ResolveTerritory(0,"148:Some Fate:10:0:0"));
    }
    [Theory][InlineData("log:unidentified")][InlineData("")][InlineData(null)]
    public void DoesNotGuessUnknownTerritory(string? key) => Assert.Equal(0u,CompletionIdentityPolicy.ResolveTerritory(0,key));
}
