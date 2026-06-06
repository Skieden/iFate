using System.Text.Json;
using System.Text.Json.Serialization;
using System.Security.Cryptography;
using System.Text;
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
    private TimeSpan retentionWindow;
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
    private readonly Configuration? configuration;
    private long nextSequence;
    private int nextId;
    private DateTime lastFilePruneUtc;
    private bool filePruneQueued;
    private bool disposed;

    public ActivityJournal(string configDirectory, IPluginLog pluginLog, Configuration? configuration = null)
    {
        this.pluginLog = pluginLog;
        this.configuration = configuration;
        Directory.CreateDirectory(configDirectory);
        this.logFilePath = Path.Combine(configDirectory, "activity-journal.jsonl");
        this.retentionWindow = TimeSpan.FromHours(this.configuration?.ActivityJournalRetentionHours ?? 12);
        this.lastFilePruneUtc = DateTime.UtcNow;
    }

    public void SetRetentionHours(int hours)
    {
        lock (this.gate)
        {
            this.retentionWindow = TimeSpan.FromHours(Math.Max(1, hours));
            try
            {
                this.RunRetentionSweepUnsafe(DateTime.UtcNow, forceFilePrune: true);
            }
            catch { }
        }
    }

    public void MigrateToEncrypted()
    {
        if (this.configuration is null) return;
        if (!(this.configuration.EncryptOnDiskTelemetry || this.configuration.EncryptActivityJournal)) return;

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
                    // already encrypted?
                    if (TryDecryptLine(line, out var _))
                    {
                        outLines.Add(line);
                        continue;
                    }

                    // try parse plaintext JSON and encrypt
                    try
                    {
                        var entry = JsonSerializer.Deserialize<ActivityJournalEntry>(line, SerializerOptions);
                        if (entry is null)
                        {
                            outLines.Add(line);
                            continue;
                        }

                        var serialized = JsonSerializer.Serialize(entry, SerializerOptions);
                        var enc = EncryptLine(serialized);
                        if (!string.IsNullOrWhiteSpace(enc))
                        {
                            outLines.Add(enc);
                            anyChange = true;
                        }
                        else
                        {
                            outLines.Add(serialized);
                        }
                    }
                    catch
                    {
                        outLines.Add(line);
                    }
                }

                if (!anyChange) return;

                var tmp = this.logFilePath + ".tmp";
                File.WriteAllLines(tmp, outLines);
                try { File.Replace(tmp, this.logFilePath, null); } catch { try { File.Copy(tmp, this.logFilePath, overwrite: true); File.Delete(tmp); } catch { } }
            }
            catch
            {
            }
        }
    }

    public void MigrateToEncrypted(bool encryptActivityJournal, bool encryptOnDiskTelemetry)
    {
        if (!(encryptActivityJournal || encryptOnDiskTelemetry)) return;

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
                        if (encryptActivityJournal || encryptOnDiskTelemetry)
                        {
                            var enc = EncryptLine(serialized);
                            if (!string.IsNullOrWhiteSpace(enc))
                            {
                                outLines.Add(enc);
                                anyChange = true;
                                continue;
                            }
                        }

                        outLines.Add(serialized);
                    }
                    catch
                    {
                        outLines.Add(line);
                    }
                }

                if (!anyChange) return;

                var tmp = this.logFilePath + ".tmp";
                File.WriteAllLines(tmp, outLines);
                try { File.Replace(tmp, this.logFilePath, null); } catch { try { File.Copy(tmp, this.logFilePath, overwrite: true); File.Delete(tmp); } catch { } }
            }
            catch
            {
            }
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
            this.pluginLog.Warning(ex, "Failed to prune old activity journal entries from {Path}", this.logFilePath);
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
                this.pluginLog.Warning(ex, "Failed to prune old activity journal entries from {Path}", this.logFilePath);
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
                var jsonLine = line;
                if (TryDecryptLine(line, out var decrypted))
                {
                    jsonLine = decrypted ?? line;
                }

                var entry = JsonSerializer.Deserialize<ActivityJournalEntry>(jsonLine, SerializerOptions);
                if (entry is null || entry.TimestampUtc < cutoffUtc)
                {
                    removedAny = true;
                    continue;
                }

                // When writing back, follow current config encryption settings
                if (this.configuration is not null && (this.configuration.EncryptOnDiskTelemetry || this.configuration.EncryptActivityJournal))
                {
                    var enc = EncryptLine(JsonSerializer.Serialize(entry, SerializerOptions));
                    if (!string.IsNullOrWhiteSpace(enc)) retainedLines.Add(enc);
                    else retainedLines.Add(JsonSerializer.Serialize(entry, SerializerOptions));
                }
                else
                {
                    retainedLines.Add(JsonSerializer.Serialize(entry, SerializerOptions));
                }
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

        // Write to temp and replace to reduce chance of data loss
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

            try { File.Replace(tmp, this.logFilePath, null); } catch { try { File.Copy(tmp, this.logFilePath, overwrite: true); File.Delete(tmp); } catch { } }
        }
        catch (IOException ex) when (IsSharingViolation(ex))
        {
            // best effort; if we can't replace the file due to sharing, leave as-is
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
            if (this.configuration is not null && (this.configuration.EncryptOnDiskTelemetry || this.configuration.EncryptActivityJournal))
            {
                try
                {
                    var enc = EncryptLine(json);
                    if (!string.IsNullOrWhiteSpace(enc))
                    {
                        writer.WriteLine(enc);
                        return;
                    }
                }
                catch { }
            }

            writer.WriteLine(json);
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
                var json = JsonSerializer.Serialize(entry, SerializerOptions);
                if (this.configuration is not null && (this.configuration.EncryptOnDiskTelemetry || this.configuration.EncryptActivityJournal))
                {
                    try
                    {
                        var enc = EncryptLine(json);
                        if (!string.IsNullOrWhiteSpace(enc))
                        {
                            writer.WriteLine(enc);
                            continue;
                        }
                    }
                    catch { }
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
            this.pluginLog.Warning(ex, "Failed to flush pending activity journal entries to {Path}", this.logFilePath);
        }
    }

    private static bool IsSharingViolation(IOException ex)
        => ex.HResult == unchecked((int)0x80070020)
            || ex.HResult == unchecked((int)0x80070021)
            || ex.Message.Contains("being used by another process", StringComparison.OrdinalIgnoreCase);

    private static string? EncryptLine(string json)
    {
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
        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        try
        {
            var bytes = Convert.FromBase64String(line);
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
