using System.Text.Json;
using System.Text.Json.Serialization;
using Dalamud.Plugin.Services;

namespace iFate.Services;

public enum ActivityJournalOrigin
{
    Manual,
    Automated,
    System,
}

public sealed class ActivityJournalEntry
{
    public int Id { get; init; }

    public long Sequence { get; init; }

    public DateTime TimestampUtc { get; init; }

    public ActivityJournalOrigin Origin { get; init; }

    public string Area { get; init; } = string.Empty;

    public string Action { get; init; } = string.Empty;

    public string? Detail { get; init; }

    public string FateKey { get; init; } = string.Empty;

    public string FateName { get; init; } = string.Empty;
}

public readonly record struct ActivityJournalSummary(
    int TotalCount,
    int ManualCount,
    int AutomatedCount,
    int SystemCount,
    ActivityJournalEntry? LatestEntry,
    string LogFilePath);

public sealed class ActivityJournal : IDisposable
{
    private const int MaxEntries = 1500;
    private static readonly TimeSpan RetentionWindow = TimeSpan.FromHours(12);
    private static readonly TimeSpan FilePruneInterval = TimeSpan.FromMinutes(15);

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly object gate = new();
    private readonly List<ActivityJournalEntry> entries = [];
    private readonly List<ActivityJournalEntry> pendingFileEntries = [];
    private readonly IPluginLog pluginLog;
    private readonly string logFilePath;
    private long nextSequence;
    private int nextId;
    private DateTime lastFilePruneUtc = DateTime.MinValue;
    private bool disposed;

    public ActivityJournal(string configDirectory, IPluginLog pluginLog)
    {
        this.pluginLog = pluginLog;
        Directory.CreateDirectory(configDirectory);
        this.logFilePath = Path.Combine(configDirectory, "activity-journal.jsonl");

        lock (this.gate)
        {
            this.RunRetentionSweepUnsafe(DateTime.UtcNow, forceFilePrune: true);
        }
    }

    public string LogFilePath => this.logFilePath;

    public ActivityJournalEntry Record(ActivityJournalOrigin origin, string area, string action, string? detail = null, string? fateKey = null, string? fateName = null)
    {
        var now = DateTime.UtcNow;
        var entry = new ActivityJournalEntry
        {
            Id = Interlocked.Increment(ref this.nextId),
            Sequence = Interlocked.Increment(ref this.nextSequence),
            TimestampUtc = now,
            Origin = origin,
            Area = string.IsNullOrWhiteSpace(area) ? "General" : area.Trim(),
            Action = string.IsNullOrWhiteSpace(action) ? "Recorded activity" : action.Trim(),
            Detail = string.IsNullOrWhiteSpace(detail) ? null : detail.Trim(),
            FateKey = fateKey?.Trim() ?? string.Empty,
            FateName = fateName?.Trim() ?? string.Empty,
        };

        lock (this.gate)
        {
            if (this.disposed)
            {
                return entry;
            }

            this.RunRetentionSweepUnsafe(now, forceFilePrune: false);
            this.FlushPendingEntriesUnsafe();
            this.entries.Add(entry);
            this.TrimEntryCountUnsafe();

            this.AppendEntryToFileUnsafe(entry);
        }

        return entry;
    }

    public IReadOnlyList<ActivityJournalEntry> GetSnapshot()
    {
        lock (this.gate)
        {
            this.TrimExpiredEntriesUnsafe(DateTime.UtcNow - RetentionWindow);
            return this.entries
                .OrderByDescending(entry => entry.Sequence)
                .ToArray();
        }
    }

    public ActivityJournalSummary GetSummary()
    {
        lock (this.gate)
        {
            this.TrimExpiredEntriesUnsafe(DateTime.UtcNow - RetentionWindow);
            var manualCount = 0;
            var automatedCount = 0;
            var systemCount = 0;
            ActivityJournalEntry? latestEntry = null;

            foreach (var entry in this.entries)
            {
                switch (entry.Origin)
                {
                    case ActivityJournalOrigin.Manual:
                        manualCount++;
                        break;
                    case ActivityJournalOrigin.Automated:
                        automatedCount++;
                        break;
                    default:
                        systemCount++;
                        break;
                }

                if (latestEntry is null || entry.Sequence > latestEntry.Sequence)
                {
                    latestEntry = entry;
                }
            }

            return new ActivityJournalSummary(this.entries.Count, manualCount, automatedCount, systemCount, latestEntry, this.logFilePath);
        }
    }

    public void ClearSession()
    {
        lock (this.gate)
        {
            this.entries.Clear();
        }
    }

    public void Dispose()
    {
        lock (this.gate)
        {
            this.disposed = true;
            this.entries.Clear();
        }
    }

    private void RunRetentionSweepUnsafe(DateTime now, bool forceFilePrune)
    {
        var cutoffUtc = now - RetentionWindow;
        this.TrimExpiredEntriesUnsafe(cutoffUtc);

        if (!forceFilePrune && (now - this.lastFilePruneUtc) < FilePruneInterval)
        {
            return;
        }

        this.lastFilePruneUtc = now;
        try
        {
            this.FlushPendingEntriesUnsafe();
            this.PruneExpiredFileUnsafe(cutoffUtc);
        }
        catch (IOException ex) when (IsSharingViolation(ex))
        {
            return;
        }
        catch (Exception ex)
        {
            this.pluginLog.Warning(ex, "Failed to prune old activity journal entries from {Path}", this.logFilePath);
        }
    }

    private void TrimExpiredEntriesUnsafe(DateTime cutoffUtc)
    {
        if (this.entries.Count == 0)
        {
            return;
        }

        this.entries.RemoveAll(entry => entry.TimestampUtc < cutoffUtc);
        this.TrimEntryCountUnsafe();
    }

    private void TrimEntryCountUnsafe()
    {
        if (this.entries.Count > MaxEntries)
        {
            this.entries.RemoveRange(0, this.entries.Count - MaxEntries);
        }
    }

    private void PruneExpiredFileUnsafe(DateTime cutoffUtc)
    {
        if (!File.Exists(this.logFilePath))
        {
            return;
        }

        var retainedLines = new List<string>();
        var removedAny = false;

        using var readStream = new FileStream(this.logFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(readStream);
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                removedAny = true;
                continue;
            }

            try
            {
                var entry = JsonSerializer.Deserialize<ActivityJournalEntry>(line, SerializerOptions);
                if (entry is null || entry.TimestampUtc < cutoffUtc)
                {
                    removedAny = true;
                    continue;
                }

                retainedLines.Add(JsonSerializer.Serialize(entry, SerializerOptions));
            }
            catch (JsonException)
            {
                removedAny = true;
            }
        }

        if (!removedAny)
        {
            return;
        }

        using var writeStream = new FileStream(this.logFilePath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        using var writer = new StreamWriter(writeStream);
        foreach (var retainedLine in retainedLines)
        {
            writer.WriteLine(retainedLine);
        }
    }

    private void AppendEntryToFileUnsafe(ActivityJournalEntry entry)
    {
        try
        {
            using var stream = new FileStream(this.logFilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            using var writer = new StreamWriter(stream);
            writer.WriteLine(JsonSerializer.Serialize(entry, SerializerOptions));
        }
        catch (IOException ex) when (IsSharingViolation(ex))
        {
            this.pendingFileEntries.Add(entry);
        }
        catch (Exception ex)
        {
            this.pluginLog.Warning(ex, "Failed to append activity journal entry {Area}: {Action}", entry.Area, entry.Action);
        }
    }

    private void FlushPendingEntriesUnsafe()
    {
        if (this.pendingFileEntries.Count == 0)
        {
            return;
        }

        try
        {
            using var stream = new FileStream(this.logFilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            using var writer = new StreamWriter(stream);
            foreach (var entry in this.pendingFileEntries)
            {
                writer.WriteLine(JsonSerializer.Serialize(entry, SerializerOptions));
            }

            this.pendingFileEntries.Clear();
        }
        catch (IOException ex) when (IsSharingViolation(ex))
        {
        }
        catch (Exception ex)
        {
            this.pluginLog.Warning(ex, "Failed to flush pending activity journal entries to {Path}", this.logFilePath);
        }
    }

    private static bool IsSharingViolation(IOException ex)
        => ex.HResult == unchecked((int)0x80070020)
            || ex.HResult == unchecked((int)0x80070021)
            || ex.Message.Contains("being used by another process", StringComparison.OrdinalIgnoreCase);
}