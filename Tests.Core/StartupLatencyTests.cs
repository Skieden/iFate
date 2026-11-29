using iFate.Services;
using Xunit;

namespace iFate.Core.Tests;

public sealed class StartupLatencyTests : IDisposable
{
    private readonly string tempDir;

    public StartupLatencyTests()
    {
        this.tempDir = Path.Combine(Path.GetTempPath(), "iFate-StartupLatencyTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(this.tempDir);
    }

    [Fact]
    public void ActivityJournalConstructor_DoesNotPruneExistingLogFile()
    {
        var logPath = Path.Combine(this.tempDir, "activity-journal.jsonl");
        File.WriteAllLines(
            logPath,
            [
                "{\"TimestampUtc\":\"2000-01-01T00:00:00Z\",\"Origin\":\"System\",\"Area\":\"Startup\",\"Action\":\"Old\"}",
                "{\"TimestampUtc\":\"2000-01-01T00:00:01Z\",\"Origin\":\"System\",\"Area\":\"Startup\",\"Action\":\"Old2\"}",
            ]);

        using var journal = new ActivityJournal(this.tempDir, new NullPluginLog(), retentionHours: 1);

        Assert.Equal(2, File.ReadLines(logPath).Count());
    }

    [Fact]
    public void TelepoAdapter_OverrideDoesNotRequireRuntimeBinding()
    {
        var called = false;
        TelepoAdapter.OverrideTeleport(id =>
        {
            called = id == 42;
            return true;
        });

        try
        {
            Assert.True(TelepoAdapter.Teleport(42));
            Assert.True(called);
        }
        finally
        {
            TelepoAdapter.OverrideTeleport(null);
        }
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(this.tempDir))
            {
                Directory.Delete(this.tempDir, recursive: true);
            }
        }
        catch
        {
        }
    }

    private sealed class NullPluginLog : IPluginLogProxy
    {
        public void Information(string message, params object[] args)
        {
        }

        public void Warning(Exception? ex, string message, params object[] args)
        {
        }

        public void Warning(string message, params object[] args)
        {
        }
    }
}
