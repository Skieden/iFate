using System.Numerics;
using iFate.Services;
using Xunit;
public sealed class ZoneMapProjectionTests
{
    [Theory]
    [InlineData(100, 21.5f)]
    [InlineData(200, 11.25f)]
    [InlineData(50, 42f)]
    public void MapCoordinatesRespectSizeFactor(float size, float center)
    {
        Assert.InRange(Vector2.Distance(new Vector2(.5f), ZoneMapProjection.MapToUv(new Vector2(center), size)), 0, .000001f);
        Assert.Equal(Vector2.Zero, ZoneMapProjection.MapToUv(Vector2.One, size));
    }
    [Fact] public void WorldOriginIsTextureCenter() => Assert.Equal(new Vector2(.5f), ZoneMapProjection.WorldToUv(Vector3.Zero,100,0,0));
    [Fact] public void TextureEdgesMatchWorldExtent()
    {
        Assert.Equal(Vector2.Zero, ZoneMapProjection.WorldToUv(new Vector3(-1024,99,-1024),100,0,0));
        Assert.Equal(Vector2.One, ZoneMapProjection.WorldToUv(new Vector3(1024,99,1024),100,0,0));
    }
    [Fact] public void AppliesScaleOffsetsAndUsesZForVerticalAxis()
    {
        Assert.Equal(new Vector2(.75f,.25f), ZoneMapProjection.WorldToUv(new Vector3(246,100,-276),200,10,20));
    }
}
