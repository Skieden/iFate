using System.Text.Json;
using iFate.Services;
using Xunit;

namespace iFate.Core.Tests;

public class RuntimeFaultRecorderTests
{
    [Fact]
    public void DefaultRecorderDoesNotSubscribeToProcessWideCaughtExceptions()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ifate-log-test-" + Guid.NewGuid());
        try
        {
            using var diagnostics = new RuntimeDiagnostics();
            using (var recorder = new RuntimeFaultRecorder(directory, diagnostics, _ => { }))
            {
                diagnostics.DiagnosticReported += (_, _) => throw new InvalidOperationException("default-caught-probe");
                Assert.Throws<InvalidOperationException>(() => diagnostics.ReportInfo("Test", "subscriber probe"));
            }
            var log = string.Join("\n", Directory.GetFiles(directory, "*.jsonl").Select(File.ReadAllText));
            Assert.DoesNotContain("CaughtException", log);
            Assert.DoesNotContain("default-caught-probe", log);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void BlockedDiskWriterCannotGrowTheQueueWithoutLimit()
    {
        var path = Path.GetTempFileName(); // A file cannot serve as the log directory.
        using var writerBlocked = new ManualResetEventSlim();
        using var allowWriter = new ManualResetEventSlim();
        try
        {
            using var diagnostics = new RuntimeDiagnostics();
            using var recorder = new RuntimeFaultRecorder(path, diagnostics, _ =>
            {
                writerBlocked.Set();
                allowWriter.Wait(TimeSpan.FromSeconds(10));
            });
            try
            {
                Assert.True(writerBlocked.Wait(TimeSpan.FromSeconds(5)));
                for (var i = 0; i < 1000; i++) recorder.Record("Error", "Test", "overload");
                Assert.True(recorder.DroppedRecordCount >= 744);
            }
            finally { allowWriter.Set(); }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RecordsCaughtExceptionFromPluginCallChain()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ifate-log-test-" + Guid.NewGuid());
        try
        {
            using var diagnostics = new RuntimeDiagnostics();
            using (var recorder = new RuntimeFaultRecorder(directory, diagnostics, _ => { }, captureCaughtExceptions: true))
            {
                try { throw new InvalidOperationException("unrelated-exception-probe"); }
                catch (InvalidOperationException) { }
                diagnostics.DiagnosticReported += (_, _) => throw new InvalidOperationException("caught-plugin-probe");
                try { diagnostics.ReportInfo("Test", "throw from subscriber"); }
                catch (InvalidOperationException) { }
            }
            var log = string.Join("\n", Directory.GetFiles(directory, "*.jsonl").Select(File.ReadAllText));
            Assert.Contains("CaughtException", log);
            Assert.Contains("caught-plugin-probe", log);
            Assert.Contains("Throwing call chain", log);
            Assert.DoesNotContain("unrelated-exception-probe", log);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void PersistsEveryRepeatedOccurrenceAndSurvivesClearingUi()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ifate-log-test-" + Guid.NewGuid());
        try
        {
            using var diagnostics = new RuntimeDiagnostics();
            var failures = new List<Exception>();
            using (var recorder = new RuntimeFaultRecorder(directory, diagnostics, failures.Add, false))
            {
                diagnostics.ReportWarning("Movement", "minor failure", new InvalidOperationException("test detail"));
                diagnostics.ReportWarning("Movement", "minor failure", new InvalidOperationException("test detail"));
                diagnostics.Clear();
                diagnostics.ReportError("IPC", "command failed");
            }
            Assert.Empty(failures);
            var rows = Directory.GetFiles(directory, "*.jsonl").SelectMany(File.ReadAllLines)
                .Select(line => JsonDocument.Parse(line)).ToArray();
            try
            {
                Assert.Equal(4, rows.Length); // lifecycle + both repeats + error
                Assert.Equal(2, rows.Count(row => row.RootElement.GetProperty("Message").GetString() == "minor failure"));
                Assert.Contains(rows, row => row.RootElement.GetProperty("Details").GetString()?.Contains("test detail") == true);
            }
            finally { foreach (var row in rows) row.Dispose(); }
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void UnwritableDestinationReportsFailureWithoutThrowingIntoCaller()
    {
        var path = Path.GetTempFileName();
        try
        {
            using var diagnostics = new RuntimeDiagnostics();
            var failures = new List<Exception>();
            using (var recorder = new RuntimeFaultRecorder(path, diagnostics, failures.Add, false))
                diagnostics.ReportError("Test", "not lost silently");
            Assert.NotEmpty(failures);
        }
        finally { File.Delete(path); }
    }
}
