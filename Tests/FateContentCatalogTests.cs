using iFate.Content;
using Xunit;

namespace iFate.Tests;

public sealed class FateContentCatalogTests
{
    [Fact]
    public void BozjanSouthernFront_IncludesResistanceMemoryEntries()
    {
        var entries = FateContentCatalog.ForZone("The Bozjan Southern Front");
        var progressKeys = entries.Select(entry => entry.ProgressKey).ToHashSet(StringComparer.Ordinal);

        Assert.Contains("tortured_memory", progressKeys);
        Assert.Contains("sorrowful_memory", progressKeys);
        Assert.Contains("harrowing_memory", progressKeys);
        Assert.Contains("bitter_memory", progressKeys);
        Assert.Contains("loathsome_memory", progressKeys);
    }

    [Fact]
    public void Zadnor_IncludesFondMemoryEntries()
    {
        var entries = FateContentCatalog.ForZone("Zadnor");
        var progressKeys = entries.Select(entry => entry.ProgressKey).ToHashSet(StringComparer.Ordinal);

        Assert.Contains("bleak_memory", progressKeys);
        Assert.Contains("lurid_memory", progressKeys);
    }

    [Fact]
    public void ResistanceMemoryCampaigns_HaveExpectedTotals()
    {
        var campaigns = FateContentCatalog.CampaignSummaries()
            .ToDictionary(campaign => campaign.CampaignKey, StringComparer.Ordinal);

        Assert.Equal(6, campaigns["resistance_will"].TargetCount);
        Assert.Equal(15, campaigns["resistance_new_path"].TargetCount);
        Assert.Equal(60, campaigns["resistance_fond_memory"].TargetCount);
    }
}
