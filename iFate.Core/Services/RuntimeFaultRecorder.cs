using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading.Channels;

namespace iFate.Services;

/// <summary>Persistent, occurrence-level diagnostics, including exceptions caught by callers.</summary>
public sealed class RuntimeFaultRecorder : IDisposable, IAsyncDisposable
{
    [ThreadStatic] private static bool recordingException;
    private const int QueueCapacity = 256;
    private const int MaximumDetailsLength = 16 * 1024;
    // Producers never wait on disk I/O. FullMode.Wait makes TryWrite report a full queue
    // so overload is counted instead of silently discarding records or growing forever.
    private readonly Channel<string> records = Channel.CreateBounded<string>(new BoundedChannelOptions(QueueCapacity)
        { SingleReader = true, AllowSynchronousContinuations = false, FullMode = BoundedChannelFullMode.Wait });
    private readonly RuntimeDiagnostics diagnostics;
    private readonly Action<Exception> onWriteFailure;
    private readonly Task writer;
    private readonly bool captureCaughtExceptions;
    private int disposed;
    private long droppedRecords;
    public string DirectoryPath { get; }
    public long DroppedRecordCount => Interlocked.Read(ref this.droppedRecords);

    public RuntimeFaultRecorder(string directory, RuntimeDiagnostics diagnostics,
        Action<Exception> onWriteFailure, bool captureCaughtExceptions = false)
    {
        this.DirectoryPath = directory;
        this.diagnostics = diagnostics;
        this.onWriteFailure = onWriteFailure;
        this.captureCaughtExceptions = captureCaughtExceptions;
        this.writer = Task.Run(this.WriteRecordsAsync);
        diagnostics.DiagnosticReported += this.OnDiagnostic;
        if (captureCaughtExceptions) AppDomain.CurrentDomain.FirstChanceException += this.OnFirstChance;
        this.Record("Info", "Lifecycle", "Persistent error recorder started", Environment.Version.ToString());
    }

    public void Record(string severity, string source, string message, string? details = null)
    {
        if (Volatile.Read(ref this.disposed) != 0) return;
        var record = JsonSerializer.Serialize(new
        {
            Utc = DateTime.UtcNow, Severity = Limit(severity, 64), Source = Limit(source, 1024), Message = Limit(message, 8192),
            Details = Limit(details, MaximumDetailsLength), Thread = Environment.CurrentManagedThreadId,
        });
        if (!this.records.Writer.TryWrite(record)) Interlocked.Increment(ref this.droppedRecords);
    }

    private static string? Limit(string? value, int length)
        => value is { Length: var size } && size > length ? value[..length] : value;

    private void OnDiagnostic(object? sender, RuntimeDiagnosticReportedEventArgs args)
        => this.Record(args.Entry.Severity.ToString(), args.Entry.Source, args.Entry.Message, args.Entry.Details);

    private void OnFirstChance(object? sender, FirstChanceExceptionEventArgs args)
    {
        if (recordingException || Volatile.Read(ref this.disposed) != 0) return;
        recordingException = true;
        try
        {
            // Inspect the throwing call chain, excluding this handler itself. Do not collect
            // unrelated exceptions from every other plugin in the process.
            var trace = new StackTrace(1, true);
            if (!trace.GetFrames().Any(frame => IsPluginFrame(frame.GetMethod()?.DeclaringType))) return;
            this.Record("CaughtException", args.Exception.Source ?? "iFate", args.Exception.Message,
                args.Exception + Environment.NewLine + "Throwing call chain:" + Environment.NewLine + trace);
        }
        catch { /* A diagnostic failure must never change the original exception flow. */ }
        finally { recordingException = false; }
    }

    private static bool IsPluginFrame(Type? type)
    {
        if (type is null || type == typeof(RuntimeFaultRecorder) || type.DeclaringType == typeof(RuntimeFaultRecorder)) return false;
        return type.Assembly.GetName().Name is "iFate" or "iFate.Core" or "iFate.Runtime";
    }

    private async Task WriteRecordsAsync()
    {
        StreamWriter? stream = null;
        string? currentDate = null;
        var part = 0;
        long reportedDropped = 0;
        try
        {
            await foreach (var record in this.records.Reader.ReadAllAsync())
            {
                try
                {
                    var date = DateTime.UtcNow.ToString("yyyy-MM-dd");
                    if (stream is null || date != currentDate || stream.BaseStream.Length >= 32 * 1024 * 1024)
                    {
                        if (stream is not null) await stream.DisposeAsync();
                        stream = null;
                        Directory.CreateDirectory(this.DirectoryPath);
                        if (date != currentDate) part = 0;
                        string path;
                        do { path = Path.Combine(this.DirectoryPath, $"ifate-errors-{date}-{part++:D3}.jsonl"); }
                        while (File.Exists(path) && new FileInfo(path).Length >= 32 * 1024 * 1024);
                        stream = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
                        // Runs only when opening/rotating a log part, on the background writer.
                        ErrorLogRetention.Prune(this.DirectoryPath, path, DateTime.UtcNow, onFailure: this.onWriteFailure);
                        currentDate = date;
                    }
                    await stream.WriteLineAsync(record);
                    var dropped = this.DroppedRecordCount;
                    if (dropped > reportedDropped)
                    {
                        await stream.WriteLineAsync(JsonSerializer.Serialize(new
                        {
                            Utc = DateTime.UtcNow, Severity = "Warning", Source = "Error recorder",
                            Message = "Log queue overloaded; records were dropped to protect the game.",
                            DroppedRecords = dropped,
                        }));
                        reportedDropped = dropped;
                    }
                }
                catch (Exception ex)
                {
                    // Bypass RuntimeDiagnostics to avoid logging recursively when disk writes fail.
                    try { this.onWriteFailure(ex); } catch { }
                    if (stream is not null) { try { await stream.DisposeAsync(); } catch { } }
                    stream = null;
                }
            }
        }
        finally { if (stream is not null) await stream.DisposeAsync(); }
    }

    public Task Complete()
    {
        if (Interlocked.Exchange(ref this.disposed, 1) == 0)
        {
            this.diagnostics.DiagnosticReported -= this.OnDiagnostic;
            if (this.captureCaughtExceptions) AppDomain.CurrentDomain.FirstChanceException -= this.OnFirstChance;
            this.records.Writer.TryComplete();
        }
        return this.writer;
    }

    public void Dispose() => this.Complete().GetAwaiter().GetResult();
    public async ValueTask DisposeAsync() => await this.Complete().ConfigureAwait(false);
}
