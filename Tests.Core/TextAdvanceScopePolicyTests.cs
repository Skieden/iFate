using iFate.Services;
using Xunit;

public sealed class TextAdvanceScopePolicyTests
{
    [Theory]
    [InlineData(true, true, false, true, true, false, false)]
    [InlineData(true, true, false, false, true, false, false)]
    [InlineData(true, false, true, false, true, false, false)]
    [InlineData(true, false, false, false, true, true, false)]
    [InlineData(true, false, false, false, false, false, true)]
    [InlineData(true, false, false, true, true, false, true)]
    [InlineData(false, false, false, false, true, false, false)]
    public void KeepControlWhileConversationOrOwnedVendorStillNeedsIt(bool armed, bool dialogue, bool collection,
        bool sameFate, bool starterFinished, bool vendor, bool expected)
        => Assert.Equal(expected, TextAdvanceScopePolicy.ShouldRelease(armed, dialogue, collection, sameFate, starterFinished, vendor));
}
