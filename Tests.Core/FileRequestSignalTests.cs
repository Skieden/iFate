using iFate.Services;
using Xunit;

namespace iFate.Core.Tests;

public sealed class FileRequestSignalTests
{
    [Fact]
    public void AtomicReplacementPublishesACompleteResponseToFileNotifications()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ifate-file-signal-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "control-response.json");
            File.WriteAllText(path, "{\"Id\":\"previous\"}");
            using var signal = new FileRequestSignal(directory, "control-response.json");
            Assert.True(signal.Consume());
            var payload = new string('x', 100_000);
            AtomicFile.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new { Id = "current", Details = payload }));
            Assert.True(SpinWait.SpinUntil(signal.Consume, TimeSpan.FromSeconds(5)));
            using var response = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            Assert.Equal("current", response.RootElement.GetProperty("Id").GetString());
            Assert.Equal(payload, response.RootElement.GetProperty("Details").GetString());
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void InitialScanAndAtomicRequestRenameWakeTheConsumer()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ifate-file-signal-" + Guid.NewGuid());
        try
        {
            using var signal = new FileRequestSignal(directory, "control-request.json");
            Assert.True(signal.Consume());
            Assert.False(signal.Consume());
            var temporary = Path.Combine(directory, "request.tmp");
            File.WriteAllText(temporary, "{\"Action\":\"status\"}");
            File.Move(temporary, Path.Combine(directory, "control-request.json"));
            Assert.True(SpinWait.SpinUntil(signal.Consume, TimeSpan.FromSeconds(5)));
            signal.Dispose();
            Assert.False(signal.Consume());
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
