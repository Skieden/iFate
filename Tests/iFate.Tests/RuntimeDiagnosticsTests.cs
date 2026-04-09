using Xunit;
using iFate.Services;

namespace iFate.Tests;

public class RuntimeDiagnosticsTests
{
    [Fact]
    public void ReportEntries_AreCountedInSummary()
    {
        using var diagnostics = new RuntimeDiagnostics();
        diagnostics.ReportInfo("Test", "info1");
        diagnostics.ReportWarning("Test", "warn1");
        diagnostics.ReportError("Test", "err1");

        var summary = diagnostics.GetSummary();
        Assert.Equal(3, summary.TotalCount);
        Assert.Equal(1, summary.ErrorCount);
        Assert.Equal(1, summary.WarningCount);
        Assert.Equal(1, summary.InfoCount);
    }
}
