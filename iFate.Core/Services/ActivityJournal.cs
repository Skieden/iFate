using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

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
    private TimeSpan retentionWindow;
    private static readonly TimeSpan FilePruneInterval = TimeSpan.FromMinutes(15);

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly object gate = new();
    private readonly List<ActivityJournalEntry> entries = new();
    private readonly List<ActivityJournalEntry> pendingFileEntries = new();
    private readonly IPluginLogProxy? pluginLog;
    private readonly string logFilePath;
    private readonly bool encryptActivityJournal;
    private long nextSequence;
    private int nextId;
    private DateTime lastFilePruneUtc;
    private bool filePruneQueued;
    private bool disposed;

    public ActivityJournal(string configDirectory, IPluginLogProxy? pluginLog = null, int? retentionHours = null, bool encryptActivityJournal = false)
    {
        this.pluginLog = pluginLog;
        this.encryptActivityJournal = encryptActivityJournal;
        Directory.CreateDirectory(configDirectory);
        this.logFilePath = Path.Combine(configDirectory, "activity-journal.jsonl");
        this.retentionWindow = TimeSpan.FromHours(Math.Clamp(retentionHours ?? 12, 1, 8760));
        this.lastFilePruneUtc = DateTime.UtcNow;
    }

    public void SetRetentionHours(int hours)
    {
        lock (this.gate)
        {
            this.retentionWindow = TimeSpan.FromHours(Math.Clamp(hours, 1, 8760));
            try
            {
                this.RunRetentionSweepUnsafe(DateTime.UtcNow, forceFilePrune: true);
            }
            catch (Exception ex)
            {
                this.pluginLog?.Warning(ex, "RunRetentionSweepUnsafe failed during SetRetentionHours");
            }
        }
    }

    public void MigrateToEncrypted(bool encryptActivityJournal)
    {
        if (!encryptActivityJournal) return;

        lock (this.gate)
        {
            try
            {
                if (!File.Exists(this.logFilePath)) return;
                var lines = File.ReadAllLines(this.logFilePath);
                var outLines = new List<string>(lines.Length);
                var anyChange = false;

                foreach (var line in lines)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    if (TryDecryptLine(line, out var _))
                    {
                        outLines.Add(line);
                        continue;
                    }

                    try
                    {
                        var entry = JsonSerializer.Deserialize<ActivityJournalEntry>(line, SerializerOptions);
                        if (entry is null)
                        {
                            outLines.Add(line);
                            continue;
                        }

                        var serialized = JsonSerializer.Serialize(entry, SerializerOptions);
                        if (encryptActivityJournal)
                        {
                            var enc = EncryptLine(serialized);
                            if (!string.IsNullOrWhiteSpace(enc))
                            {
                                outLines.Add(enc);
                                anyChange = true;
                                continue;
                            }
                        }

                        throw new CryptographicException("Activity journal encryption failed; the original journal was preserved.");
                    }
                    catch (JsonException)
                    {
                        outLines.Add(line);
                    }
                }

                if (!anyChange) return;

                var tmp = this.logFilePath + ".tmp";
                File.WriteAllLines(tmp, outLines);
                this.ReplaceJournalFileWithFallbackUnsafe(tmp, "encrypted migration");
            }
            catch (Exception ex)
            {
                this.pluginLog?.Warning(ex, "ActivityJournal.MigrateToEncrypted failed");
            }
        }
    }

    public void MigrateToEncrypted()
    {
        this.MigrateToEncrypted(this.encryptActivityJournal);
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
            this.TrimExpiredEntriesUnsafe(DateTime.UtcNow - this.retentionWindow);
            return this.entries
                .OrderByDescending(entry => entry.Sequence)
                .ToArray();
        }
    }

    public ActivityJournalSummary GetSummary()
    {
        lock (this.gate)
        {
            this.TrimExpiredEntriesUnsafe(DateTime.UtcNow - this.retentionWindow);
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
            if (this.disposed) return;
            this.FlushPendingEntriesUnsafe();
            this.disposed = true;
            this.entries.Clear();
        }
    }

    private void RunRetentionSweepUnsafe(DateTime now, bool forceFilePrune)
    {
        var cutoffUtc = now - this.retentionWindow;
        this.TrimExpiredEntriesUnsafe(cutoffUtc);

        if (!forceFilePrune && (now - this.lastFilePruneUtc) < FilePruneInterval)
        {
            return;
        }

        this.lastFilePruneUtc = now;
        if (!forceFilePrune)
        {
            this.QueueFilePruneUnsafe(cutoffUtc);
            return;
        }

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
            this.pluginLog?.Warning(ex, "Failed to prune old activity journal entries from {Path}", this.logFilePath);
        }
    }

    private void QueueFilePruneUnsafe(DateTime cutoffUtc)
    {
        if (this.filePruneQueued || this.disposed)
        {
            return;
        }

        this.filePruneQueued = true;
        _ = Task.Run(() =>
        {
            try
            {
                lock (this.gate)
                {
                    if (this.disposed)
                    {
                        return;
                    }

                    this.FlushPendingEntriesUnsafe();
                    this.PruneExpiredFileUnsafe(cutoffUtc);
                }
            }
            catch (IOException ex) when (IsSharingViolation(ex))
            {
            }
            catch (Exception ex)
            {
                this.pluginLog?.Warning(ex, "Failed to prune old activity journal entries from {Path}", this.logFilePath);
            }
            finally
            {
                lock (this.gate)
                {
                    this.filePruneQueued = false;
                }
            }
        });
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

        List<string> retainedLines = [];
        var removedAny = false;

        using (var readStream = new FileStream(this.logFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var reader = new StreamReader(readStream))
        {
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                removedAny = true;
                continue;
            }

            try
            {
                var jsonLine = line;
                var wasEncrypted = TryDecryptLine(line, out var decrypted);
                if (wasEncrypted)
                {
                    jsonLine = decrypted ?? line;
                }

                // An opaque record may belong to another Windows account. Retention
                // cannot establish its age and must not destroy it.
                if (!wasEncrypted && !line.AsSpan().TrimStart().StartsWith("{"))
                {
                    retainedLines.Add(line);
                    continue;
                }

                var entry = JsonSerializer.Deserialize<ActivityJournalEntry>(jsonLine, SerializerOptions);
                if (entry is null || entry.TimestampUtc < cutoffUtc)
                {
                    removedAny = true;
                    continue;
                }

                if (this.encryptActivityJournal)
                {
                    var enc = wasEncrypted ? line : EncryptLine(JsonSerializer.Serialize(entry, SerializerOptions));
                    if (!string.IsNullOrWhiteSpace(enc)) retainedLines.Add(enc);
                    else throw new CryptographicException("Activity journal encryption failed; the original journal was preserved.");
                    removedAny |= !wasEncrypted;
                }
                else
                {
                    retainedLines.Add(JsonSerializer.Serialize(entry, SerializerOptions));
                    removedAny |= wasEncrypted;
                }
            }
            catch (JsonException)
            {
                retainedLines.Add(line);
            }
        }
        }

        if (!removedAny)
        {
            return;
        }

        try
        {
            var tmp = this.logFilePath + ".tmp";
            using (var writeStream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(writeStream))
            {
                foreach (var retainedLine in retainedLines)
                {
                    writer.WriteLine(retainedLine);
                }
            }

            this.ReplaceJournalFileWithFallbackUnsafe(tmp, "retention prune");
        }
        catch (IOException ex) when (IsSharingViolation(ex))
        {
            this.pluginLog?.Warning(ex, "Could not replace activity journal during retention prune because the file is in use: {Path}", this.logFilePath);
            return;
        }
    }

    private void AppendEntryToFileUnsafe(ActivityJournalEntry entry)
    {
        try
        {
            using var stream = new FileStream(this.logFilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            using var writer = new StreamWriter(stream);
            var json = JsonSerializer.Serialize(entry, SerializerOptions);
            if (this.encryptActivityJournal)
            {
                try
                {
                    var enc = EncryptLine(json);
                    if (!string.IsNullOrWhiteSpace(enc))
                    {
                        writer.WriteLine(enc);
                        return;
                    }
                    this.pluginLog?.Warning("Failed to encrypt activity journal entry; entry skipped rather than written in plaintext.");
                    return;
                }
                catch (Exception ex)
                {
                    this.pluginLog?.Warning(ex, "Failed to encrypt activity journal entry before write; entry skipped");
                    return;
                }
            }

            writer.WriteLine(json);
        }
        catch (IOException ex) when (IsSharingViolation(ex))
        {
            this.pendingFileEntries.Add(entry);
            if (this.pendingFileEntries.Count > MaxEntries) this.pendingFileEntries.RemoveAt(0);
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "Failed to append activity journal entry {Area}: {Action}", entry.Area, entry.Action);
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
                var json = JsonSerializer.Serialize(entry, SerializerOptions);
                if (this.encryptActivityJournal)
                {
                    try
                    {
                        var enc = EncryptLine(json);
                        if (!string.IsNullOrWhiteSpace(enc))
                        {
                            writer.WriteLine(enc);
                            continue;
                        }
                        this.pluginLog?.Warning("Failed to encrypt pending activity journal entry; entry skipped rather than written in plaintext.");
                        continue;
                    }
                    catch (Exception ex)
                    {
                        this.pluginLog?.Warning(ex, "Failed to decrypt pending activity journal entry; entry skipped");
                        continue;
                    }
                }

                writer.WriteLine(json);
            }

            this.pendingFileEntries.Clear();
        }
        catch (IOException ex) when (IsSharingViolation(ex))
        {
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "Failed to flush pending activity journal entries to {Path}", this.logFilePath);
        }
    }

    private static bool IsSharingViolation(IOException ex)
        => ex.HResult == unchecked((int)0x80070020)
            || ex.HResult == unchecked((int)0x80070021)
            || ex.Message.Contains("being used by another process", StringComparison.OrdinalIgnoreCase);

    private void ReplaceJournalFileWithFallbackUnsafe(string tmp, string operation)
    {
        try
        {
            File.Replace(tmp, this.logFilePath, null);
            return;
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "File.Replace failed for activity journal during {Operation}; trying copy fallback", operation);
        }

        try
        {
            File.Copy(tmp, this.logFilePath, overwrite: true);
            File.Delete(tmp);
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "Copy fallback failed for activity journal during {Operation}", operation);
        }
    }

    private static string? EncryptLine(string json)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(protectedBytes);
        }
        catch
        {
            return null;
        }
    }

    private static bool TryDecryptLine(string line, out string? json)
    {
        json = null;
        if (string.IsNullOrWhiteSpace(line) || line.AsSpan().TrimStart().StartsWith("{"))
        {
            return false;
        }

        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            var buffer = new byte[line.Length];
            if (!Convert.TryFromBase64String(line, buffer, out var written)) return false;
            var bytes = buffer.AsSpan(0, written).ToArray();
            var unprotected = ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser);
            json = Encoding.UTF8.GetString(unprotected);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
