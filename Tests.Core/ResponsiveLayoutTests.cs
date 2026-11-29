using iFate.Services;
using Xunit;

public sealed class ResponsiveLayoutTests
{
    [Theory] [InlineData(200, 1)] [InlineData(330, 2)] [InlineData(660, 4)] [InlineData(2000, 4)]
    public void MetricColumnsFitTheirMinimumWidth(float width, int expected)
        => Assert.Equal(expected, ResponsiveLayout.Columns(width, 155, 4));
    [Fact] public void LargeFontsMoveSidebarAndOverviewBreakpoints()
    {
        Assert.False(ResponsiveLayout.UseSidebar(800, 13)); Assert.True(ResponsiveLayout.UseSidebar(1000, 13));
        Assert.False(ResponsiveLayout.UseSidebar(1000, 26));
        Assert.False(ResponsiveLayout.SplitOverview(500, 13)); Assert.True(ResponsiveLayout.SplitOverview(700, 13));
        Assert.False(ResponsiveLayout.SplitOverview(700, 26));
    }
    [Fact] public void InvalidWidthsAndShortWindowsCannotCreateNegativeChildSizes()
    {
        Assert.Equal(1, ResponsiveLayout.Columns(float.NaN, 155, 4));
        Assert.Equal(1, ResponsiveLayout.Columns(-100, 155, 4));
        Assert.Equal(1, ResponsiveLayout.BodyHeight(50, 150));
        Assert.Equal(242, ResponsiveLayout.BodyHeight(400, 150));
    }
}
