namespace iFate.Services;

public enum RuntimeDiagnosticSeverity
{
    Info,
    Warning,
    Error,
}

public sealed class RuntimeDiagnosticEntry
{
    public int Id { get; init; }

    public long Sequence { get; set; }

    public RuntimeDiagnosticSeverity Severity { get; init; }

    public string Source { get; init; } = string.Empty;

    public string Message { get; init; } = string.Empty;

    public string? Details { get; set; }

    public DateTime FirstSeenUtc { get; init; }

    public DateTime LastSeenUtc { get; set; }

    public int Count { get; set; } = 1;

    public DateTime LastToastUtc { get; set; }
}

public readonly record struct RuntimeDiagnosticSummary(
    int TotalCount,
    int ErrorCount,
    int WarningCount,
    int InfoCount,
    RuntimeDiagnosticEntry? LatestEntry);

public sealed class RuntimeDiagnosticReportedEventArgs : EventArgs
{
    public RuntimeDiagnosticReportedEventArgs(RuntimeDiagnosticEntry entry, bool mirrorToExternalLog)
    {
        this.Entry = entry;
        this.MirrorToExternalLog = mirrorToExternalLog;
    }

    public RuntimeDiagnosticEntry Entry { get; }

    public bool MirrorToExternalLog { get; }
}

public sealed class RuntimeDiagnostics : IDisposable
{
    private const int MaxEntries = 200;
    private const int MaxDetailsLength = 6000;
    private const int ToastDeduplicationSeconds = 10;

    private readonly object gate = new();
    private readonly List<RuntimeDiagnosticEntry> entries = new();
    private readonly Dictionary<string, RuntimeDiagnosticEntry> entriesByFingerprint = new(StringComparer.Ordinal);
    private readonly Queue<RuntimeDiagnosticEntry> toastQueue = new();
    private long nextSequence;
    private int nextId;
    private bool disposed;

    public event EventHandler<RuntimeDiagnosticReportedEventArgs>? DiagnosticReported;

    public RuntimeDiagnosticEntry ReportInfo(string source, string message, string? details = null, bool enqueueToast = false, bool mirrorToExternalLog = false)
        => this.Report(RuntimeDiagnosticSeverity.Info, source, message, null, details, enqueueToast, mirrorToExternalLog);

    public RuntimeDiagnosticEntry ReportWarning(string source, string message, Exception? exception = null, string? details = null, bool enqueueToast = false, bool mirrorToExternalLog = false)
        => this.Report(RuntimeDiagnosticSeverity.Warning, source, message, exception, details, enqueueToast, mirrorToExternalLog);

    public RuntimeDiagnosticEntry ReportError(string source, string message, Exception? exception = null, string? details = null, bool enqueueToast = true, bool mirrorToExternalLog = false)
        => this.Report(RuntimeDiagnosticSeverity.Error, source, message, exception, details, enqueueToast, mirrorToExternalLog);

    public RuntimeDiagnosticSummary GetSummary()
    {
        lock (this.gate)
        {
            var errorCount = 0;
            var warningCount = 0;
            var infoCount = 0;
            RuntimeDiagnosticEntry? latestEntry = null;

            foreach (var entry in this.entries)
            {
                switch (entry.Severity)
                {
                    case RuntimeDiagnosticSeverity.Error:
                        errorCount++;
                        break;
                    case RuntimeDiagnosticSeverity.Warning:
                        warningCount++;
                        break;
                    default:
                        infoCount++;
                        break;
                }

                if (latestEntry is null || entry.Sequence > latestEntry.Sequence)
                {
                    latestEntry = entry;
                }
            }

            return new RuntimeDiagnosticSummary(this.entries.Count, errorCount, warningCount, infoCount, latestEntry);
        }
    }

    public IReadOnlyList<RuntimeDiagnosticEntry> GetSnapshot()
    {
        lock (this.gate)
        {
            return this.entries
                .OrderByDescending(entry => entry.Sequence)
                .ToArray();
        }
    }

    public bool TryDequeueToast(out RuntimeDiagnosticEntry? entry)
    {
        lock (this.gate)
        {
            if (this.toastQueue.Count == 0)
            {
                entry = null;
                return false;
            }

            entry = this.toastQueue.Dequeue();
            return true;
        }
    }

    public void Clear()
    {
        lock (this.gate)
        {
            this.entries.Clear();
            this.entriesByFingerprint.Clear();
            this.toastQueue.Clear();
        }
    }

    public void Dispose()
    {
        lock (this.gate)
        {
            this.disposed = true;
            this.entries.Clear();
            this.entriesByFingerprint.Clear();
            this.toastQueue.Clear();
        }
    }

    private RuntimeDiagnosticEntry Report(RuntimeDiagnosticSeverity severity, string source, string message, Exception? exception, string? details, bool enqueueToast, bool mirrorToExternalLog)
    {
        var now = DateTime.UtcNow;
        var normalizedSource = string.IsNullOrWhiteSpace(source) ? "General" : source.Trim();
        var normalizedMessage = string.IsNullOrWhiteSpace(message)
            ? (exception?.Message ?? severity.ToString())
            : message.Trim();
        var normalizedDetails = BuildDetails(details, exception);
        RuntimeDiagnosticEntry? reportedEntry = null;

        lock (this.gate)
        {
            if (this.disposed)
            {
                return new RuntimeDiagnosticEntry
                {
                    Id = 0,
                    Sequence = 0,
                    Severity = severity,
                    Source = normalizedSource,
                    Message = normalizedMessage,
                    Details = normalizedDetails,
                    FirstSeenUtc = now,
                    LastSeenUtc = now,
                };
            }

            var fingerprint = BuildFingerprint(severity, normalizedSource, normalizedMessage, normalizedDetails);
            if (!this.entriesByFingerprint.TryGetValue(fingerprint, out var entry))
            {
                entry = new RuntimeDiagnosticEntry
                {
                    Id = ++this.nextId,
                    Sequence = ++this.nextSequence,
                    Severity = severity,
                    Source = normalizedSource,
                    Message = normalizedMessage,
                    Details = normalizedDetails,
                    FirstSeenUtc = now,
                    LastSeenUtc = now,
                };

                this.entries.Add(entry);
                this.entriesByFingerprint[fingerprint] = entry;
                this.TrimOverflowUnsafe();
            }
            else
            {
                entry.Sequence = ++this.nextSequence;
                entry.LastSeenUtc = now;
                entry.Count++;

                if (string.IsNullOrWhiteSpace(entry.Details) && !string.IsNullOrWhiteSpace(normalizedDetails))
                {
                    entry.Details = normalizedDetails;
                }
            }

            if (enqueueToast && (entry.Count == 1 || (now - entry.LastToastUtc).TotalSeconds >= ToastDeduplicationSeconds))
            {
                entry.LastToastUtc = now;
                while (this.toastQueue.Count >= MaxEntries) this.toastQueue.Dequeue();
                this.toastQueue.Enqueue(entry);
            }

            reportedEntry = entry;
        }

        if (reportedEntry is not null)
        {
            this.DiagnosticReported?.Invoke(this, new RuntimeDiagnosticReportedEventArgs(reportedEntry, mirrorToExternalLog));
            return reportedEntry;
        }

        return new RuntimeDiagnosticEntry
        {
            Id = 0,
            Sequence = 0,
            Severity = severity,
            Source = normalizedSource,
            Message = normalizedMessage,
            Details = normalizedDetails,
            FirstSeenUtc = now,
            LastSeenUtc = now,
        };
    }

    private void TrimOverflowUnsafe()
    {
        while (this.entries.Count > MaxEntries)
        {
            var oldestEntry = this.entries.MinBy(entry => entry.Sequence);
            if (oldestEntry is null)
            {
                break;
            }

            this.entries.Remove(oldestEntry);
            var fingerprint = BuildFingerprint(oldestEntry.Severity, oldestEntry.Source, oldestEntry.Message, oldestEntry.Details);
            this.entriesByFingerprint.Remove(fingerprint);
        }
    }

    private static string BuildFingerprint(RuntimeDiagnosticSeverity severity, string source, string message, string? details)
        => string.Join("|", severity, source, message, details ?? string.Empty);

    private static string? BuildDetails(string? details, Exception? exception)
    {
        var sections = new List<string>(2);
        if (!string.IsNullOrWhiteSpace(details))
        {
            sections.Add(details.Trim());
        }

        if (exception is not null)
        {
            sections.Add(exception.ToString());
        }

        if (sections.Count == 0)
        {
            return null;
        }

        var combined = string.Join(Environment.NewLine + Environment.NewLine, sections);
        if (combined.Length <= MaxDetailsLength)
        {
            return combined;
        }

        return combined[..MaxDetailsLength] + Environment.NewLine + "...";
    }
}
