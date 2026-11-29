using System.Numerics;
using iFate.Services;
using Xunit;

namespace iFate.Tests.Core;

public sealed class AetheryteMapPositionTests
{
    [Theory]
    // Values independently read from this client's MapMarker sheet.
    [InlineData(616, 1504, 100, -408f, 480f)] // Camp Broken Glass; network coordinates are 0,0.
    [InlineData(1182, 1150, 100, 158f, 126f)] // Anagnorisis.
    [InlineData(480, 1290, 100, -544f, 266f)] // Reah Tahra.
    [InlineData(1778, 995, 100, 754f, -29f)] // Fort Jobb; network coordinates are 554,10487.
    [InlineData(1094, 1080, 200, 35f, 28f)] // New Gridania at 200% texture scale.
    public void MapMarkersProduceTerritoryCoordinates(int x, int y, ushort scale, float expectedX, float expectedZ)
    {
        Assert.True(AetheryteMapPosition.TryFromMarker(x, y, scale, 0, 0, out var position));
        Assert.Equal(new Vector2(expectedX, expectedZ), position);
    }
    [Fact]
    public void MapOffsetsAreInvertedAndMissingScaleIsRejected()
    {
        Assert.True(AetheryteMapPosition.TryFromMarker(1124, 924, 200, 10, -20, out var position));
        Assert.Equal(new Vector2(40, -30), position);
        Assert.False(AetheryteMapPosition.TryFromMarker(1124, 924, 0, 0, 0, out _));
    }
}
