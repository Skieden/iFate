namespace iFate.Services;

/// <summary>File events wake a framework-thread consumer without recurring disk polling.</summary>
public sealed class FileRequestSignal : IDisposable
{
    private readonly FileSystemWatcher watcher;
    private int pending = 1; // Consume an existing request once after startup as well.
    private int disposed;

    public FileRequestSignal(string directory, string filename)
    {
        Directory.CreateDirectory(directory);
        this.watcher = new FileSystemWatcher(directory, filename)
        { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
        try
        {
            this.watcher.Created += this.OnChanged;
            this.watcher.Changed += this.OnChanged;
            this.watcher.Renamed += this.OnChanged;
            this.watcher.Error += this.OnError;
            this.watcher.EnableRaisingEvents = true;
        }
        catch { this.watcher.Dispose(); throw; }
    }

    public bool Consume() => Volatile.Read(ref this.disposed) == 0 && Interlocked.Exchange(ref this.pending, 0) != 0;
    private void OnChanged(object sender, FileSystemEventArgs args)
    { if (Volatile.Read(ref this.disposed) == 0) Interlocked.Exchange(ref this.pending, 1); }
    private void OnError(object sender, ErrorEventArgs args)
    { if (Volatile.Read(ref this.disposed) == 0) Interlocked.Exchange(ref this.pending, 1); }
    public void Dispose()
    {
        if (Interlocked.Exchange(ref this.disposed, 1) == 0) this.watcher.Dispose();
    }
}
