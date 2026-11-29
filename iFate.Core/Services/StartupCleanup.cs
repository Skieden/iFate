namespace iFate.Services;

/// <summary>Rolls back resources acquired before a plugin constructor completes.</summary>
public sealed class StartupCleanup(Action<Exception> reportFailure) : IDisposable
{
    private readonly Stack<Action> cleanup = [];
    public void Add(Action release) => this.cleanup.Push(release);
    public void Commit() => this.cleanup.Clear();
    public void Dispose()
    {
        while (this.cleanup.TryPop(out var release))
        {
            try { release(); }
            catch (Exception ex)
            {
                try { reportFailure(ex); } catch { /* Continue releasing the other resources. */ }
            }
        }
    }
}
