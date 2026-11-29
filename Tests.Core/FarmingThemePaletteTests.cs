using iFate.Services;
using Xunit;
public sealed class FarmingThemePaletteTests
{
    [Theory][InlineData(false)][InlineData(true)]
    public void DropdownThemesChangeTheWorkspaceAccent(bool light)
    {
        var azure=FarmingThemePalette.Accent("Azure",light);
        var emerald=FarmingThemePalette.Accent("Emerald",light);
        var crimson=FarmingThemePalette.Accent("Crimson",light);
        Assert.True(azure.Z>azure.X && azure.Z>azure.Y);
        Assert.True(emerald.Y>emerald.X && emerald.Y>emerald.Z);
        Assert.True(crimson.X>crimson.Y && crimson.X>crimson.Z);
        Assert.NotEqual(azure,FarmingThemePalette.Accent("Violet",light));
    }
}
