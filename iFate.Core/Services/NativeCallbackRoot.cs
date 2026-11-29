using System.Runtime.InteropServices;

namespace iFate.Services;

/// <summary>Keeps a native callback alive until detachment has succeeded, including failure paths.</summary>
public sealed class NativeCallbackRoot
{
    private GCHandle handle;
    public bool IsRooted => this.handle.IsAllocated;
    public NativeCallbackRoot(Delegate callback) => this.handle = GCHandle.Alloc(callback);
    public void ReleaseAfter(Action detach)
    {
        if (!this.IsRooted) return;
        detach(); // Throwing intentionally retains the root: native code may still reference it.
        this.handle.Free();
    }
}
