using iFate.Services;
using Xunit;

public sealed class NativeCallbackAndProviderTests
{
    [Fact] public void NativeCallbackRemainsRootedThroughoutDetachment()
    {
        var root = new NativeCallbackRoot((Action)(() => { }));
        root.ReleaseAfter(() => Assert.True(root.IsRooted));
        Assert.False(root.IsRooted);
        root.ReleaseAfter(() => throw new Exception("Must not detach twice"));
    }
    [Fact] public void FailedDetachmentRetainsCallbackUntilSuccessfulRetry()
    {
        var root = new NativeCallbackRoot((Action)(() => { }));
        try
        {
            Assert.Throws<InvalidOperationException>(() => root.ReleaseAfter(() => throw new InvalidOperationException()));
            Assert.True(root.IsRooted);
        }
        finally { root.ReleaseAfter(() => { }); }
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (NativeCallbackRoot Root, WeakReference<Delegate> Callback) CreateRootedCallback()
    {
        var payload = new object();
        Action callback = () => GC.KeepAlive(payload);
        return (new NativeCallbackRoot(callback), new WeakReference<Delegate>(callback));
    }
    [Fact] public void NativeCallbackSurvivesFullGarbageCollectionWhileInstalled()
    {
        var (root, weak) = CreateRootedCallback();
        try
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            Assert.True(weak.TryGetTarget(out var callback));
            Assert.IsType<Action>(callback)();
        }
        finally { root.ReleaseAfter(() => { }); }
    }
    [Theory]
    [InlineData(false, false, false)] [InlineData(true, false, true)]
    [InlineData(false, true, false)] [InlineData(true, true, false)]
    public void RebornCanNeverOwnBossModCommands(bool standard, bool reborn, bool allowed)
        => Assert.Equal(allowed, BossModProviderPolicy.CanUse([("BossMod", standard), ("BossModReborn", reborn)]));
}
