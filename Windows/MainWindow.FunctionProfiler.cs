﻿using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using Dalamud.Bindings.ImGui;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private static readonly TimeSpan RuntimeFunctionWarningCooldown = TimeSpan.FromSeconds(10);
    private const double RuntimeFunctionDefaultThresholdMs = 8d;
    private const int RuntimeFunctionProfilerDisplayCount = 16;

    private readonly object runtimeFunctionProfileGate = new();
    private readonly Dictionary<string, RuntimeFunctionProfileStats> runtimeFunctionProfiles = new(StringComparer.Ordinal);

    private sealed class RuntimeFunctionProfileStats
    {
        public string Name { get; init; } = string.Empty;

        public long CallCount { get; set; }

        public long SlowCallCount { get; set; }

        public double TotalMilliseconds { get; set; }

        public double LastMilliseconds { get; set; }

        public double MaxMilliseconds { get; set; }

        public DateTime LastSeenUtc { get; set; }

        public DateTime LastWarningUtc { get; set; }
    }

    private readonly record struct RuntimeFunctionProfileSnapshot(
        string Name,
        long CallCount,
        long SlowCallCount,
        double LastMilliseconds,
        double AverageMilliseconds,
        double MaxMilliseconds,
        DateTime LastSeenUtc);

    internal readonly struct RuntimeFunctionScope : IDisposable
    {
        private readonly MainWindow? owner;
        private readonly string scopeName;
        private readonly double warningThresholdMs;
        private readonly string? details;
        private readonly bool reportWarning;
        private readonly long startTimestamp;

        public RuntimeFunctionScope(MainWindow owner, string scopeName, double warningThresholdMs, string? details, bool reportWarning)
        {
            this.owner = owner;
            this.scopeName = scopeName;
            this.warningThresholdMs = warningThresholdMs;
            this.details = details;
            this.reportWarning = reportWarning;
            this.startTimestamp = Stopwatch.GetTimestamp();
        }

        public void Dispose()
        {
            if (this.owner is null || this.startTimestamp == 0)
            {
                return;
            }

            var elapsedMs = Stopwatch.GetElapsedTime(this.startTimestamp).TotalMilliseconds;
            this.owner.RecordRuntimeFunctionSample(this.scopeName, elapsedMs, this.warningThresholdMs, this.details, this.reportWarning);
        }
    }

    internal RuntimeFunctionScope ProfileRuntimeFunction(double warningThresholdMs = RuntimeFunctionDefaultThresholdMs, string? details = null, bool reportWarning = true, [CallerMemberName] string memberName = "")
        => new(this, memberName, warningThresholdMs, details, reportWarning);

    internal RuntimeFunctionScope ProfileRuntimeScope(string scopeName, double warningThresholdMs = RuntimeFunctionDefaultThresholdMs, string? details = null, bool reportWarning = true)
        => new(this, scopeName, warningThresholdMs, details, reportWarning);

    private void RecordRuntimeFunctionSample(string scopeName, double elapsedMs, double warningThresholdMs, string? details, bool reportWarning)
    {
        if (string.IsNullOrWhiteSpace(scopeName))
        {
            return;
        }

        var now = DateTime.UtcNow;
        var shouldReport = false;
        long callCount;
        long slowCallCount;
        double averageMs;
        double maxMs;

        lock (this.runtimeFunctionProfileGate)
        {
            if (!this.runtimeFunctionProfiles.TryGetValue(scopeName, out var stats))
            {
                stats = new RuntimeFunctionProfileStats { Name = scopeName };
                this.runtimeFunctionProfiles[scopeName] = stats;
            }

            stats.CallCount++;
            stats.TotalMilliseconds += elapsedMs;
            stats.LastMilliseconds = elapsedMs;
            stats.MaxMilliseconds = Math.Max(stats.MaxMilliseconds, elapsedMs);
            stats.LastSeenUtc = now;

            if (elapsedMs >= warningThresholdMs)
            {
                stats.SlowCallCount++;
                shouldReport = reportWarning && (stats.CallCount == 1 || (now - stats.LastWarningUtc) >= RuntimeFunctionWarningCooldown);
                if (shouldReport)
                {
                    stats.LastWarningUtc = now;
                }
            }

            callCount = stats.CallCount;
            slowCallCount = stats.SlowCallCount;
            averageMs = stats.TotalMilliseconds / Math.Max(1, stats.CallCount);
            maxMs = stats.MaxMilliseconds;
        }

        if (!shouldReport)
        {
            return;
        }

        var detailLines = new List<string>
        {
            $"Last: {elapsedMs:0.0}ms",
            $"Average: {averageMs:0.0}ms",
            $"Max: {maxMs:0.0}ms",
            $"Calls: {callCount}",
            $"Slow calls: {slowCallCount}",
            $"Threshold: {warningThresholdMs:0.0}ms",
        };

        if (!string.IsNullOrWhiteSpace(details))
        {
            detailLines.Add(details);
        }

        this.ReportRuntimeWarning(
            "Function profiler",
            $"{scopeName} took {elapsedMs:0.0}ms.",
            details: string.Join(Environment.NewLine, detailLines),
            showToast: false);
    }

    private RuntimeFunctionProfileSnapshot[] GetRuntimeFunctionProfileSnapshot(int take = RuntimeFunctionProfilerDisplayCount)
    {
        lock (this.runtimeFunctionProfileGate)
        {
            return this.runtimeFunctionProfiles.Values
                .Select(stats => new RuntimeFunctionProfileSnapshot(
                    stats.Name,
                    stats.CallCount,
                    stats.SlowCallCount,
                    stats.LastMilliseconds,
                    stats.TotalMilliseconds / Math.Max(1, stats.CallCount),
                    stats.MaxMilliseconds,
                    stats.LastSeenUtc))
                .OrderByDescending(stats => stats.MaxMilliseconds)
                .ThenByDescending(stats => stats.AverageMilliseconds)
                .ThenByDescending(stats => stats.LastMilliseconds)
                .Take(Math.Max(1, take))
                .ToArray();
        }
    }

    private int GetRuntimeFunctionProfileCount()
    {
        lock (this.runtimeFunctionProfileGate)
        {
            return this.runtimeFunctionProfiles.Count;
        }
    }

    private void ClearRuntimeFunctionProfiles()
    {
        lock (this.runtimeFunctionProfileGate)
        {
            this.runtimeFunctionProfiles.Clear();
        }
    }

    private void DrawRuntimeFunctionProfiler()
    {
        if (!ImGui.CollapsingHeader("Function profiler", ImGuiTreeNodeFlags.DefaultOpen))
        {
            return;
        }

        var snapshot = this.GetRuntimeFunctionProfileSnapshot();
        var trackedCount = this.GetRuntimeFunctionProfileCount();
        var hotScopeCount = snapshot.Count(stats => stats.SlowCallCount > 0);
        var summaryColor = trackedCount == 0
            ? new Vector4(0.68f, 0.68f, 0.74f, 1f)
            : hotScopeCount > 0
                ? GetDiagnosticSeverityColor(RuntimeDiagnosticSeverity.Warning)
                : new Vector4(0.44f, 0.86f, 0.58f, 1f);

        ImGui.TextWrapped("Per-function timings are sampled across the hot runtime path. Slow calls emit diagnostics; aggregates stay here for in-session review.");
        ImGui.TextColored(
            summaryColor,
            trackedCount == 0
                ? "No function timing samples captured yet."
                : $"Tracking {trackedCount} runtime scopes. Showing hottest {Math.Min(RuntimeFunctionProfilerDisplayCount, trackedCount)} by max time.");

        if (ImGui.Button("Clear function profiler"))
        {
            this.ClearRuntimeFunctionProfiles();
        }

        if (snapshot.Length == 0)
        {
            return;
        }

        if (!ImGui.BeginTable(
                "iFateFunctionProfilerTable",
                6,
                ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingStretchProp,
                new Vector2(0f, 220f)))
        {
            return;
        }

        ImGui.TableSetupColumn("Scope");
        ImGui.TableSetupColumn("Calls");
        ImGui.TableSetupColumn("Slow");
        ImGui.TableSetupColumn("Last");
        ImGui.TableSetupColumn("Avg");
        ImGui.TableSetupColumn("Max");
        ImGui.TableHeadersRow();

        foreach (var stats in snapshot)
        {
            ImGui.TableNextRow();

            ImGui.TableSetColumnIndex(0);
            ImGui.TextUnformatted(stats.Name);

            ImGui.TableSetColumnIndex(1);
            ImGui.TextUnformatted(stats.CallCount.ToString());

            ImGui.TableSetColumnIndex(2);
            var slowColor = stats.SlowCallCount > 0
                ? GetDiagnosticSeverityColor(RuntimeDiagnosticSeverity.Warning)
                : new Vector4(0.68f, 0.68f, 0.74f, 1f);
            ImGui.TextColored(slowColor, stats.SlowCallCount.ToString());

            ImGui.TableSetColumnIndex(3);
            ImGui.TextUnformatted($"{stats.LastMilliseconds:0.0}ms");

            ImGui.TableSetColumnIndex(4);
            ImGui.TextUnformatted($"{stats.AverageMilliseconds:0.0}ms");

            ImGui.TableSetColumnIndex(5);
            ImGui.TextUnformatted($"{stats.MaxMilliseconds:0.0}ms");
        }

        ImGui.EndTable();
    }
}
