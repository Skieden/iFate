using System.Runtime.InteropServices;
using iFate.Services;
using Xunit;

namespace iFate.Tests;

public sealed class NpcDialogueVisibilityTests
{
    [Fact] public void MissingAddonCannotOwnDialogue()
        => Assert.False(AddonInterop.IsAddonVisibleAndReady(nint.Zero));

    [Fact] public void HiddenNativeAddonIsIgnoredBeforeCheckingItsOtherNativeState()
    {
        var buffer = Marshal.AllocHGlobal(4096);
        try
        {
            Marshal.Copy(new byte[4096], 0, buffer, 4096);
            Assert.False(AddonInterop.IsAddonVisibleAndReady(buffer));
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
}
