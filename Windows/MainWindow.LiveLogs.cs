using System.Numerics;
using Dalamud.Bindings.ImGui;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const int MaxOverlayLogEntries = 1200;
    private readonly List<OverlayLogEntry> overlayLogEntries = [];
    private bool overlayLogAutoScroll = true;
    private bool overlayLogShowManual = true;
    private bool overlayLogShowAutomated = true;
    private bool overlayLogShowSystem = true;
    private bool overlayLogShowWarnings = true;
    private bool overlayLogShowErrors = true;
    private readonly object overlayLogLock = new();

    private void AppendOverlayActionLog(ActivityJournalOrigin origin, string area, string action, string? detail = null)
    {
        var title = string.IsNullOrWhiteSpace(area) ? action : $"{area}: {action}";
        this.AppendOverlayLogCore(origin, OverlayLogSeverity.Info, title, detail);
    }

    private void AppendOverlayDiagnosticLog(RuntimeDiagnosticSeverity severity, string source, string message, string? detail = null)
    {
        var resolvedSeverity = severity switch
        {
            RuntimeDiagnosticSeverity.Error => OverlayLogSeverity.Error,
            RuntimeDiagnosticSeverity.Warning => OverlayLogSeverity.Warning,
            _ => OverlayLogSeverity.Info,
        };
        var title = string.IsNullOrWhiteSpace(source) ? message : $"{source}: {message}";
        this.AppendOverlayLogCore(ActivityJournalOrigin.System, resolvedSeverity, title, detail);
    }

    private void AppendOverlayRouteStatusLog(string message)
        => this.AppendOverlayLogCore(this.GetCurrentActivityOrigin(), OverlayLogSeverity.Info, $"Route: {message}", null);

    private void AppendOverlayLogCore(ActivityJournalOrigin origin, OverlayLogSeverity severity, string title, string? detail)
    {
        lock (this.overlayLogLock)
        {
            this.overlayLogEntries.Add(new OverlayLogEntry(DateTime.UtcNow, origin, severity, title, detail));
            if (this.overlayLogEntries.Count > MaxOverlayLogEntries)
            {
                this.overlayLogEntries.RemoveRange(0, this.overlayLogEntries.Count - MaxOverlayLogEntries);
            }
        }
    }

    private OverlayLogEntry[] GetOverlayLogSnapshot()
    {
        lock (this.overlayLogLock)
        {
            return this.overlayLogEntries.ToArray();
        }
    }

    private void ClearOverlayLogs()
    {
        lock (this.overlayLogLock)
        {
            this.overlayLogEntries.Clear();
        }
    }

    private void DrawLiveLogsTab(bool compact)
    {
        var entries = this.GetOverlayLogSnapshot();
        var movementActive = this.MovementAutomation.routeNavigation.Task is not null
            || this.MovementAutomation.routeNavigation.UsesSimpleMove
            || this.MovementAutomation.movementIpc.IsPathRunning()
            || this.MovementAutomation.movementIpc.IsSimpleMovePathfindInProgress();
        var movementLabel = movementActive
            ? (this.MovementAutomation.routeNavigation.UsesSimpleMove ? "Active (SimpleMove)" : "Active (Path)")
            : "Idle";
        var currentTarget = this.targetManager.Target;
        var targetLocked = currentTarget is not null && currentTarget.Address != IntPtr.Zero;
        var targetLabel = targetLocked
            ? $"{currentTarget!.Name} ({Vector3.Distance(this.objectTable.LocalPlayer?.Position ?? Vector3.Zero, currentTarget.Position):0}y)"
            : "None";
        var interaction = this.activeFateInteraction;
        var engagementActive = this.condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat]
            || (interaction?.CombatEngageMoveActive ?? false)
            || (interaction?.NativeCombatActive ?? false)
            || (interaction?.BossModCombatActive ?? false)
            || (interaction?.WrathComboCombatActive ?? false)
            || (interaction?.RotationSolverCombatActive ?? false);
        var engagementLabel = engagementActive ? "Engaged" : "Idle";

        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Live action log");
        ImGui.TextWrapped("Live stream of iFate actions, route state changes, and runtime warnings/errors.");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Entries {entries.Length}/{MaxOverlayLogEntries}");
        ImGui.Separator();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Live trackers");
        ImGui.TextColored(movementActive ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Movement: {movementLabel}");
        ImGui.TextColored(targetLocked ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.95f, 0.78f, 0.34f, 1f), $"Target lock: {targetLabel}");
        ImGui.TextColored(engagementActive ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Engagement: {engagementLabel}");
        ImGui.Separator();

        if (ImGui.Button("Clear live log"))
        {
            this.ClearOverlayLogs();
        }

        ImGui.SameLine();
        if (ImGui.Button("Copy latest"))
        {
            if (entries.Length > 0)
            {
                var latest = entries[^1];
                ImGui.SetClipboardText($"{latest.TimestampUtc.ToLocalTime():HH:mm:ss} [{latest.Origin}] [{latest.Severity}] {latest.Title}{(string.IsNullOrWhiteSpace(latest.Detail) ? string.Empty : $" | {latest.Detail}")}");
            }
        }

        ImGui.SameLine();
        ImGui.Checkbox("Auto-scroll", ref this.overlayLogAutoScroll);

        ImGui.Checkbox("Manual", ref this.overlayLogShowManual);
        ImGui.SameLine();
        ImGui.Checkbox("Automated", ref this.overlayLogShowAutomated);
        ImGui.SameLine();
        ImGui.Checkbox("System", ref this.overlayLogShowSystem);
        ImGui.SameLine();
        ImGui.Checkbox("Warnings", ref this.overlayLogShowWarnings);
        ImGui.SameLine();
        ImGui.Checkbox("Errors", ref this.overlayLogShowErrors);

        var feedHeight = compact ? 220f : 340f;
        if (!this.BeginCollapsiblePanel("iFateLiveLogsFeed", "Live feed", new Vector2(0f, feedHeight)))
        {
            return;
        }

        var renderedAny = false;
        foreach (var entry in entries)
        {
            if (!this.ShouldRenderOverlayLogEntry(entry))
            {
                continue;
            }

            renderedAny = true;
            this.DrawOverlayLogEntry(entry);
        }

        if (!renderedAny)
        {
            ImGui.TextWrapped("No live log entries match the current filters.");
        }
        else if (this.overlayLogAutoScroll)
        {
            ImGui.SetScrollHereY(1f);
        }

        EndCollapsiblePanel();
    }

    private bool ShouldRenderOverlayLogEntry(OverlayLogEntry entry)
    {
        var originVisible = entry.Origin switch
        {
            ActivityJournalOrigin.Manual => this.overlayLogShowManual,
            ActivityJournalOrigin.Automated => this.overlayLogShowAutomated,
            _ => this.overlayLogShowSystem,
        };
        if (!originVisible)
        {
            return false;
        }

        return entry.Severity switch
        {
            OverlayLogSeverity.Warning => this.overlayLogShowWarnings,
            OverlayLogSeverity.Error => this.overlayLogShowErrors,
            _ => true,
        };
    }

    private void DrawOverlayLogEntry(OverlayLogEntry entry)
    {
        var color = entry.Severity switch
        {
            OverlayLogSeverity.Error => new Vector4(0.92f, 0.42f, 0.42f, 1f),
            OverlayLogSeverity.Warning => new Vector4(0.95f, 0.78f, 0.34f, 1f),
            _ => entry.Origin switch
            {
                ActivityJournalOrigin.Manual => new Vector4(0.52f, 0.82f, 0.95f, 1f),
                ActivityJournalOrigin.Automated => new Vector4(0.95f, 0.78f, 0.34f, 1f),
                _ => new Vector4(0.68f, 0.68f, 0.74f, 1f),
            },
        };

        var severityLabel = entry.Severity switch
        {
            OverlayLogSeverity.Error => "Error",
            OverlayLogSeverity.Warning => "Warn",
            _ => "Info",
        };

        ImGui.TextColored(color, $"{entry.TimestampUtc.ToLocalTime():HH:mm:ss} [{entry.Origin}] [{severityLabel}] {entry.Title}");
        if (!string.IsNullOrWhiteSpace(entry.Detail))
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), entry.Detail);
        }
    }

    private sealed record OverlayLogEntry(DateTime TimestampUtc, ActivityJournalOrigin Origin, OverlayLogSeverity Severity, string Title, string? Detail);

    private enum OverlayLogSeverity
    {
        Info,
        Warning,
        Error,
    }
}
