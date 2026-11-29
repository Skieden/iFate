using System.Text.Json;
using iFate.Services;
using Xunit;

namespace iFate.Tests.Core;

public sealed class ActivityJournalRetentionTests
{
    [Fact]
    public void RetentionPreservesOpaqueAndMalformedRecordsWhileRemovingKnownExpiredEntries()
    {
        var directory = Path.Combine(Path.GetTempPath(), "iFate-Retention", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "activity-journal.jsonl");
            var opaque = "unreadable record from another account";
            var malformed = "{broken-json";
            File.WriteAllLines(path, [opaque, malformed,
                JsonSerializer.Serialize(new ActivityJournalEntry { TimestampUtc = DateTime.UtcNow.AddDays(-2), Action = "Expired" })]);
            using var journal = new ActivityJournal(directory, retentionHours: 1);
            journal.SetRetentionHours(1);
            Assert.Equal(new[] { opaque, malformed }, File.ReadAllLines(path));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void PlaintextRetentionDoesNotThrowBase64FormatExceptions()
    {
        var directory = Path.Combine(Path.GetTempPath(), "iFate-Retention", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var caught = 0;
        var thread = Environment.CurrentManagedThreadId;
        EventHandler<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs> handler = (_, args) =>
        {
            if (Environment.CurrentManagedThreadId == thread && args.Exception is FormatException) caught++;
        };
        try
        {
            File.WriteAllText(Path.Combine(directory, "activity-journal.jsonl"),
                JsonSerializer.Serialize(new ActivityJournalEntry { TimestampUtc = DateTime.UtcNow, Action = "Keep" }));
            using var journal = new ActivityJournal(directory, retentionHours: 1);
            AppDomain.CurrentDomain.FirstChanceException += handler;
            journal.SetRetentionHours(1);
            Assert.Equal(0, caught);
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= handler;
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void RetentionClosesItsReaderBeforeAtomicallyReplacingTheJournal()
    {
        var directory = Path.Combine(Path.GetTempPath(), "iFate-Retention", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "activity-journal.jsonl");
            File.WriteAllLines(path, new[]
            {
                JsonSerializer.Serialize(new ActivityJournalEntry { TimestampUtc = DateTime.UtcNow.AddDays(-2), Action = "Expired" }),
                JsonSerializer.Serialize(new ActivityJournalEntry { TimestampUtc = DateTime.UtcNow, Action = "Keep" }),
            });
            var log = new CaptureLog();
            using var journal = new ActivityJournal(directory, log, retentionHours: 1);
            journal.SetRetentionHours(1);
            Assert.Single(File.ReadLines(path));
            Assert.DoesNotContain(log.Warnings, message => message.Contains("fallback", StringComparison.OrdinalIgnoreCase));
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private sealed class CaptureLog : IPluginLogProxy
    {
        public List<string> Warnings { get; } = [];
        public void Information(string message, params object[] args) { }
        public void Warning(Exception? ex, string message, params object[] args) => this.Warnings.Add(message);
        public void Warning(string message, params object[] args) => this.Warnings.Add(message);
    }
}
