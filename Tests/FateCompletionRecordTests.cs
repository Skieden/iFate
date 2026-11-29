using Newtonsoft.Json;
using Xunit;

namespace iFate.Tests;

public sealed class FateCompletionRecordTests
{
    [Fact]
    public void GoldCompletion_RoundTripsRatingAndDetectionSource()
    {
        var expected = new FateCompletionRecord
        {
            Key = "fate:123",
            Name = "Test FATE",
            TerritoryTypeRowId = 456,
            CompletedUtc = new DateTime(2026, 7, 15, 12, 0, 0, DateTimeKind.Utc),
            Applied = true,
            Rating = FateCompletionRating.Gold,
            DetectionSource = "Dalamud live chat",
        };

        var json = JsonConvert.SerializeObject(expected);
        var actual = JsonConvert.DeserializeObject<FateCompletionRecord>(json);

        Assert.NotNull(actual);
        Assert.Equal(FateCompletionRating.Gold, actual.Rating);
        Assert.Equal("Dalamud live chat", actual.DetectionSource);
        Assert.Equal(expected.Key, actual.Key);
        Assert.Equal(expected.CompletedUtc, actual.CompletedUtc);
    }

    [Fact]
    public void LegacyCompletion_WithoutRating_RemainsBackwardCompatible()
    {
        const string json = "{\"Key\":\"legacy\",\"Name\":\"Old FATE\"}";

        var actual = JsonConvert.DeserializeObject<FateCompletionRecord>(json);

        Assert.NotNull(actual);
        Assert.Equal(FateCompletionRating.Unknown, actual.Rating);
        Assert.Equal(string.Empty, actual.DetectionSource);
    }
}
