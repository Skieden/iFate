using System.Numerics;
using Dalamud.Bindings.ImGui;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private readonly RuntimeDiagnostics diagnostics;
    private bool showInformationalDiagnostics;
    private bool autoScrollDiagnostics = true;
    private bool showManualActivityEntries = true;
    private bool showAutomatedActivityEntries = true;
    private bool showSystemActivityEntries = true;
    private bool autoScrollActivityJournal = true;
    private string? lastRuntimeHealthSnapshot;

    private void ProcessRealtimeDiagnostics()
    {
        if (!string.IsNullOrEmpty(this.toastMessage) && DateTime.UtcNow <= this.toastExpirationUtc)
        {
            return;
        }

        if (!this.diagnostics.TryDequeueToast(out var entry) || entry is null)
        {
            return;
        }

        var durationMs = entry.Severity == RuntimeDiagnosticSeverity.Error ? 6500 : 4500;
        var sourcePrefix = string.IsNullOrWhiteSpace(entry.Source) ? string.Empty : $"{entry.Source}: ";
        this.ShowToast($"{GetDiagnosticSeverityLabel(entry.Severity)}: {sourcePrefix}{entry.Message}", durationMs, GetDiagnosticSeverityColor(entry.Severity));
    }

    private void DrawDiagnosticsTab()
    {
        var summary = this.diagnostics.GetSummary();
        var entries = this.diagnostics.GetSnapshot();

        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Realtime diagnostics");
        ImGui.TextWrapped("Warnings, errors, swallowed UI exceptions, operational failures, and profiled slow runtime scopes are captured here in-session as they happen.");

        var summaryColor = summary.ErrorCount > 0
            ? GetDiagnosticSeverityColor(RuntimeDiagnosticSeverity.Error)
            : summary.WarningCount > 0
                ? GetDiagnosticSeverityColor(RuntimeDiagnosticSeverity.Warning)
                : new Vector4(0.44f, 0.86f, 0.58f, 1f);
        var summaryText = summary.TotalCount == 0
            ? "No diagnostics captured in this session."
            : $"Errors {summary.ErrorCount}  |  Warnings {summary.WarningCount}  |  Info {summary.InfoCount}";
        ImGui.TextColored(summaryColor, summaryText);

        if (summary.LatestEntry is not null)
        {
            ImGui.TextColored(
                new Vector4(0.68f, 0.68f, 0.74f, 1f),
                $"Latest: {summary.LatestEntry.LastSeenUtc.ToLocalTime():HH:mm:ss}  |  {TruncateText($"{summary.LatestEntry.Source}: {summary.LatestEntry.Message}", 120)}");
        }

        ImGui.Spacing();
        this.DrawExternalCompatibilitySnapshot();
        ImGui.Spacing();
        this.DrawRuntimeHealthSnapshot();

        // Recent movement recovery metrics (from activity journal)
        try
        {
            var recentWindow = TimeSpan.FromMinutes(30);
            var cutoff = DateTime.UtcNow - recentWindow;
            var activity = this.activityJournal.GetSnapshot();
            var recentAttempts = activity.Count(e => string.Equals(e.Action, "MovementRecoveryAttempt", StringComparison.Ordinal));
            var recentSucceeded = activity.Count(e => string.Equals(e.Action, "MovementRecoverySucceeded", StringComparison.Ordinal));
            if (recentAttempts > 0 || recentSucceeded > 0)
            {
                ImGui.Spacing();
                ImGui.TextColored(new Vector4(0.95f, 0.78f, 0.34f, 1f), $"Recent movement recoveries (30m): Attempts {recentAttempts}  |  Successes {recentSucceeded}");
            }
        }
        catch { }

        if (ImGui.Button("Clear feed"))
        {
            this.diagnostics.Clear();
            this.toastMessage = null;
        }

        ImGui.SameLine();
        var hasLatestEntry = summary.LatestEntry is not null;
        ImGui.BeginDisabled(!hasLatestEntry);
        if (ImGui.Button("Copy latest") && summary.LatestEntry is not null)
        {
            ImGui.SetClipboardText(this.BuildDiagnosticClipboardText(summary.LatestEntry));
        }

        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.Checkbox("Show info entries", ref this.showInformationalDiagnostics);
        ImGui.SameLine();
        ImGui.Checkbox("Auto-scroll", ref this.autoScrollDiagnostics);

        ImGui.Spacing();
        this.DrawRuntimeFunctionProfiler();
        ImGui.Spacing();
        if (!this.BeginCollapsiblePanel("iFateDiagnosticsFeed", "Diagnostics feed", new Vector2(0f, 0f)))
        {
            return;
        }

        var renderedAny = false;
        foreach (var entry in entries)
        {
            if (!this.showInformationalDiagnostics && entry.Severity == RuntimeDiagnosticSeverity.Info)
            {
                continue;
            }

            renderedAny = true;
            this.DrawDiagnosticEntry(entry);
        }

        if (!renderedAny)
        {
            ImGui.TextWrapped("No diagnostics match the current filters yet.");
        }
        else if (this.autoScrollDiagnostics)
        {
            ImGui.SetScrollHereY(1f);
        }

        EndCollapsiblePanel();

        ImGui.Spacing();
        this.DrawActivityJournalPanel();
    }

    private void DrawExternalCompatibilitySnapshot()
    {
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "External compatibility snapshot");

        var bossModAvailable = this.bossModIpc.IsAvailable();
        var wrathAvailable = this.wrathComboIpc.IsAvailable();
        var rotationAvailable = this.rotationSolverIpc.IsAvailable();
        var vnavmeshAvailable = this.MovementAutomation.movementIpc.IsVnavmeshAvailable();
        var vnavmeshReady = this.MovementAutomation.movementIpc.IsVnavmeshReady();
        var lifestreamAvailable = this.MovementAutomation.movementIpc.IsLifestreamAvailable();

        var green = new Vector4(0.44f, 0.86f, 0.58f, 1f);
        var amber = new Vector4(0.92f, 0.76f, 0.38f, 1f);
        var red = new Vector4(0.92f, 0.42f, 0.42f, 1f);
        var neutral = new Vector4(0.68f, 0.68f, 0.74f, 1f);

        var integrationCount = (bossModAvailable ? 1 : 0)
            + (wrathAvailable ? 1 : 0)
            + (rotationAvailable ? 1 : 0)
            + (vnavmeshAvailable ? 1 : 0)
            + (lifestreamAvailable ? 1 : 0);
        var overallColor = integrationCount >= 3 ? green : integrationCount >= 2 ? amber : red;
        ImGui.TextColored(overallColor, $"Detected integrations: {integrationCount}/5");

        ImGui.TextColored(bossModAvailable ? green : neutral,
            $"BossMod: {(bossModAvailable ? "Detected" : "Not detected")}  |  Preset {(this.bossModIpc.SupportsPresetControl() ? "Yes" : "No")}  |  AI preset {(this.bossModIpc.SupportsAiPresetControl() ? "Yes" : "No")}  |  Active module {(this.bossModIpc.SupportsActiveModuleQueries() ? "Yes" : "No")}");

        ImGui.TextColored(wrathAvailable ? green : neutral,
            $"Wrath Combo: {(wrathAvailable ? "Detected" : "Not detected")}  |  Lease {(this.wrathComboIpc.SupportsLeaseControl() ? "Yes" : "No")}  |  Auto state {(this.wrathComboIpc.SupportsAutoRotationStateControl() ? "Yes" : "No")}  |  Job ready {(this.wrathComboIpc.SupportsJobReadinessControl() ? "Yes" : "No")}");

        ImGui.TextColored(rotationAvailable ? green : neutral,
            $"Rotation Solver: {(rotationAvailable ? "Detected" : "Not detected")}  |  Mode switch {(this.rotationSolverIpc.SupportsModeSwitching() ? "Yes" : "No")}");

        var navColor = !vnavmeshAvailable ? neutral : (vnavmeshReady ? green : amber);
        ImGui.TextColored(navColor,
            $"vnavmesh: {(vnavmeshAvailable ? "Detected" : "Not detected")}  |  Ready {(vnavmeshReady ? "Yes" : "No")}");

        ImGui.TextColored(lifestreamAvailable ? green : neutral,
            $"Lifestream: {(lifestreamAvailable ? "Detected" : "Not detected")}");

        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Not detected means iFate will automatically degrade to safe fallback behavior.");
        ImGui.Spacing();
        this.DrawPluginCompatibilityMatrix(bossModAvailable, wrathAvailable, rotationAvailable, vnavmeshAvailable, vnavmeshReady, lifestreamAvailable);
    }

    private void DrawPluginCompatibilityMatrix(bool bossModAvailable, bool wrathAvailable, bool rotationAvailable, bool vnavmeshAvailable, bool vnavmeshReady, bool lifestreamAvailable)
    {
        var green = new Vector4(0.44f, 0.86f, 0.58f, 1f);
        var amber = new Vector4(0.92f, 0.76f, 0.38f, 1f);
        var neutral = new Vector4(0.68f, 0.68f, 0.74f, 1f);

        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Compatibility matrix");

        ImGui.TextColored(vnavmeshAvailable && vnavmeshReady ? green : amber, $"Required: vnavmesh {(vnavmeshAvailable ? (vnavmeshReady ? "ready" : "detected but not ready") : "not detected")}");
        ImGui.TextColored(lifestreamAvailable ? green : amber, $"Recommended: Lifestream {(lifestreamAvailable ? "detected" : "not detected")}");

        var bossModStatus = bossModAvailable ? "detected" : "not detected";
        var wrathStatus = wrathAvailable ? "detected" : "not detected";
        var rotationStatus = rotationAvailable ? "detected" : "not detected";
        ImGui.TextColored((bossModAvailable || wrathAvailable || rotationAvailable) ? green : neutral, $"Optional combat helpers: BossMod {bossModStatus} | Wrath Combo {wrathStatus} | Rotation Solver {rotationStatus}");

        var sonarEnabled = this.configuration.EnableSonarRelayIngestion;
        ImGui.TextColored(sonarEnabled ? green : neutral, $"Optional intel feed: Sonar relay {(sonarEnabled ? "enabled in iFate config" : "disabled in iFate config")}");

        var conflictRisk = wrathAvailable && rotationAvailable;
        ImGui.TextColored(conflictRisk ? amber : neutral, conflictRisk
            ? "Notes: Wrath Combo and Rotation Solver are both present; keep one primary combat backend profile active per job."
            : "Notes: No major plugin conflicts detected from current integrations.");
    }

    private void DrawActivityJournalPanel()
    {
        var summary = this.activityJournal.GetSummary();
        var entries = this.activityJournal.GetSnapshot();

        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Activity journal");
        ImGui.TextWrapped("Manual interventions, automation stage changes, route/status updates, mapped-completion work, and mirrored trace/diagnostic details are recorded here and appended to the session journal file. Entries older than 12 hours are filtered out and pruned automatically.");

        var summaryColor = summary.ManualCount > 0
            ? GetActivityOriginColor(ActivityJournalOrigin.Manual)
            : summary.AutomatedCount > 0
                ? GetActivityOriginColor(ActivityJournalOrigin.Automated)
                : new Vector4(0.44f, 0.86f, 0.58f, 1f);
        var summaryText = summary.TotalCount == 0
            ? "No activity entries captured in this session yet."
            : $"Manual {summary.ManualCount}  |  Automated {summary.AutomatedCount}  |  System {summary.SystemCount}";
        ImGui.TextColored(summaryColor, summaryText);

        if (summary.LatestEntry is not null)
        {
            ImGui.TextColored(
                new Vector4(0.68f, 0.68f, 0.74f, 1f),
                $"Latest: {summary.LatestEntry.TimestampUtc.ToLocalTime():HH:mm:ss}  |  {TruncateText($"{summary.LatestEntry.Area}: {summary.LatestEntry.Action}", 120)}");
        }

        if (ImGui.Button("Clear session journal"))
        {
            this.activityJournal.ClearSession();
        }

        ImGui.SameLine();
        if (ImGui.Button("Copy journal path"))
        {
            ImGui.SetClipboardText(summary.LogFilePath);
        }

        ImGui.SameLine();
        if (ImGui.Button("Run self-audit"))
        {
            try
            {
                if (this.selfAuditService is null)
                {
                    this.ShowToast("Self-audit unavailable", 3000);
                }
                else
                {
                    var path = this.selfAuditService.RunAudit();
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        ImGui.SetClipboardText(path);
                        this.ShowToast($"Audit saved: {System.IO.Path.GetFileName(path)}", 4200);
                        try { this.activityJournal.Record(ActivityJournalOrigin.Manual, "SelfAudit", "Manual run", path); } catch { }
                    }
                    else
                    {
                        this.ShowToast("Audit failed", 3000);
                    }
                }
            }
            catch (Exception ex)
            {
                this.ShowToast("Audit error", 3000);
                this.pluginLog?.Warning(ex, "Run self-audit UI handler threw");
            }
        }

        ImGui.SameLine();
        ImGui.Checkbox("Manual", ref this.showManualActivityEntries);
        ImGui.SameLine();
        ImGui.Checkbox("Automated", ref this.showAutomatedActivityEntries);
        ImGui.SameLine();
        ImGui.Checkbox("System", ref this.showSystemActivityEntries);
        ImGui.SameLine();
        ImGui.Checkbox("Auto-scroll journal", ref this.autoScrollActivityJournal);

        if (!this.BeginCollapsiblePanel("iFateActivityJournalFeed", "Activity journal feed", new Vector2(0f, this.configuration.CompactWindow ? 240f : 320f)))
        {
            return;
        }

        var renderedAny = false;
        foreach (var entry in entries)
        {
            if (!this.ShouldRenderActivityEntry(entry))
            {
                continue;
            }

            renderedAny = true;
            this.DrawActivityJournalEntry(entry);
        }

        if (!renderedAny)
        {
            ImGui.TextWrapped("No activity journal entries match the current filters yet.");
        }
        else if (this.autoScrollActivityJournal)
        {
            ImGui.SetScrollHereY(1f);
        }

        EndCollapsiblePanel();
    }

    private void DrawRuntimeHealthSnapshot()
    {
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Runtime health snapshot");

        var green = new Vector4(0.44f, 0.86f, 0.58f, 1f);
        var amber = new Vector4(0.92f, 0.76f, 0.38f, 1f);
        var red = new Vector4(0.92f, 0.42f, 0.42f, 1f);
        var neutral = new Vector4(0.68f, 0.68f, 0.74f, 1f);

        var hasRoute = this.MovementAutomation.activeRoute is not null || this.MovementAutomation.activeArrival is not null;
        var routeTaskActive = this.MovementAutomation.routeNavigation.Task is not null && !this.MovementAutomation.routeNavigation.Task.IsCompleted;
        var playbackActive = this.MovementAutomation.movementIpc.IsPathRunning() || this.MovementAutomation.movementIpc.IsSimpleMovePathfindInProgress() || this.MovementAutomation.routeNavigation.UsesSimpleMove;
        var retryPending = this.MovementAutomation.deferredRouteRetryUtc > DateTime.UtcNow;
        var retrySeconds = retryPending ? (this.MovementAutomation.deferredRouteRetryUtc - DateTime.UtcNow).TotalSeconds : 0d;

        var routeColor = hasRoute
            ? (retryPending ? amber : green)
            : neutral;

        var healthLevel = "Healthy";
        var healthColor = green;
        if (retryPending || (this.presenceTelemetryService is { } p && p.GetStatus().Enabled && !p.GetStatus().PublishedOnline))
        {
            healthLevel = "Degraded";
            healthColor = amber;
        }

        if ((this.presenceTelemetryService is { } p2 && !string.IsNullOrWhiteSpace(p2.GetStatus().LastError))
            || (this.sightingsTelemetryService is { } s2 && !string.IsNullOrWhiteSpace(s2.GetFlushStatus().LastFlushError)))
        {
            healthLevel = "Unhealthy";
            healthColor = red;
        }

        ImGui.TextColored(healthColor, $"Overall health: {healthLevel}");
        ImGui.SameLine();
        if (ImGui.SmallButton("Copy health snapshot"))
        {
            var snapshot = this.BuildRuntimeHealthSnapshotText(healthLevel, hasRoute, routeTaskActive, playbackActive, retryPending, retrySeconds);
            ImGui.SetClipboardText(snapshot);
            this.lastRuntimeHealthSnapshot = snapshot;
            this.ShowToast("Health snapshot copied.", 2200, new Vector4(0.44f, 0.86f, 0.58f, 1f));
        }

        ImGui.TextColored(routeColor, $"Route: {(hasRoute ? "Armed" : "Idle")}  |  Task {(routeTaskActive ? "Active" : "Idle")}  |  Playback {(playbackActive ? "Active" : "Idle")}");
        ImGui.TextColored(
            retryPending ? amber : neutral,
            retryPending
                ? $"Backoff: retry in {retrySeconds:0.0}s (attempt {this.MovementAutomation.deferredRouteRetryCount})"
                : "Backoff: no deferred retry pending.");

        if (this.presenceTelemetryService is { } presenceService)
        {
            var status = presenceService.GetStatus();
            var presenceColor = !string.IsNullOrWhiteSpace(status.LastError)
                ? red
                : status.PublishedOnline
                    ? green
                    : status.Enabled && status.CollectorConfigured
                        ? amber
                        : neutral;
            ImGui.TextColored(presenceColor, $"Presence: {status.Status}");

            if (status.LastSuccessUtc is { } successUtc)
            {
                ImGui.TextColored(neutral, $"Presence last success: {FormatPresenceTelemetryAge(successUtc)} ago");
            }
            else if (status.LastAttemptUtc is { } attemptUtc)
            {
                ImGui.TextColored(neutral, $"Presence last attempt: {FormatPresenceTelemetryAge(attemptUtc)} ago");
            }
        }

        if (this.sightingsTelemetryService is { } sightingsService)
        {
            var flush = sightingsService.GetFlushStatus();
            var queueColor = flush.QueueLength == 0
                ? green
                : flush.QueueLength < flush.FlushThreshold
                    ? amber
                    : red;
            var flushColor = flush.FlushInProgress ? amber : neutral;

            ImGui.TextColored(queueColor, $"Sightings queue: {flush.QueueLength} item{(flush.QueueLength == 1 ? string.Empty : "s")} (threshold {flush.FlushThreshold})");
            ImGui.TextColored(flushColor, $"Sightings flush: {(flush.FlushInProgress ? "In progress" : "Idle")}");
            ImGui.TextColored(neutral, $"Sightings totals: enqueued {flush.TotalEnqueued} | publish failures {flush.TotalPublishFailures} | requeues {flush.TotalRequeues} | persist failures {flush.TotalPersistFailures}");

            if (flush.LastFlushSuccessUtc != DateTime.MinValue)
            {
                ImGui.TextColored(neutral, $"Sightings last flush success: {FormatPresenceTelemetryAge(flush.LastFlushSuccessUtc)} ago");
            }

            if (!string.IsNullOrWhiteSpace(flush.LastFlushError))
            {
                ImGui.TextColored(red, $"Sightings last flush error: {flush.LastFlushError}");
            }
        }
    }

    private string BuildRuntimeHealthSnapshotText(
        string healthLevel,
        bool hasRoute,
        bool routeTaskActive,
        bool playbackActive,
        bool retryPending,
        double retrySeconds)
    {
        var lines = new List<string>
        {
            $"Captured UTC: {DateTime.UtcNow:O}",
            $"Plugin version: {this.buildVersion}",
            $"Overall: {healthLevel}",
            $"Route: {(hasRoute ? "Armed" : "Idle")} | Task {(routeTaskActive ? "Active" : "Idle")} | Playback {(playbackActive ? "Active" : "Idle")}",
            retryPending
                ? $"Backoff: retry in {retrySeconds:0.0}s (attempt {this.MovementAutomation.deferredRouteRetryCount})"
                : "Backoff: none",
        };

        if (this.presenceTelemetryService is { } presenceService)
        {
            var status = presenceService.GetStatus();
            lines.Add($"Presence: {status.Status}");
            if (status.LastSuccessUtc is { } successUtc)
            {
                lines.Add($"Presence last success: {FormatPresenceTelemetryAge(successUtc)} ago");
            }
            else if (status.LastAttemptUtc is { } attemptUtc)
            {
                lines.Add($"Presence last attempt: {FormatPresenceTelemetryAge(attemptUtc)} ago");
            }

            if (!string.IsNullOrWhiteSpace(status.LastError))
            {
                lines.Add($"Presence error: {status.LastError}");
            }
        }

        if (this.sightingsTelemetryService is { } sightingsService)
        {
            var flush = sightingsService.GetFlushStatus();
            lines.Add($"Sightings queue: {flush.QueueLength} (threshold {flush.FlushThreshold})");
            lines.Add($"Sightings flush: {(flush.FlushInProgress ? "In progress" : "Idle")}");
            lines.Add($"Sightings totals: enqueued {flush.TotalEnqueued} | publish failures {flush.TotalPublishFailures} | requeues {flush.TotalRequeues} | persist failures {flush.TotalPersistFailures}");
            if (flush.LastFlushSuccessUtc != DateTime.MinValue)
            {
                lines.Add($"Sightings last flush success: {FormatPresenceTelemetryAge(flush.LastFlushSuccessUtc)} ago");
            }

            if (!string.IsNullOrWhiteSpace(flush.LastFlushError))
            {
                lines.Add($"Sightings flush error: {flush.LastFlushError}");
            }
        }

        return string.Join(Environment.NewLine, lines);
    }

    private void DrawDiagnosticEntry(RuntimeDiagnosticEntry entry)
    {
        var headerColor = GetDiagnosticSeverityColor(entry.Severity);
        var label = $"{entry.LastSeenUtc.ToLocalTime():HH:mm:ss} [{GetDiagnosticSeverityLabel(entry.Severity)}] {entry.Source}: {TruncateText(entry.Message, 120)}";
        if (entry.Count > 1)
        {
            label += $"  x{entry.Count}";
        }

        ImGui.PushID(entry.Id);
        ImGui.PushStyleColor(ImGuiCol.Header, BuildHeaderColor(headerColor, 0.24f));
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, BuildHeaderColor(headerColor, 0.34f));
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, BuildHeaderColor(headerColor, 0.42f));
        var isOpen = ImGui.CollapsingHeader(label, ImGuiTreeNodeFlags.SpanAvailWidth);
        ImGui.PopStyleColor(3);

        if (isOpen)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"First seen: {entry.FirstSeenUtc.ToLocalTime():G}");
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Last seen: {entry.LastSeenUtc.ToLocalTime():G}");
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Occurrences: {entry.Count}");

            if (!string.IsNullOrWhiteSpace(entry.Details))
            {
                ImGui.Spacing();
                ImGui.TextWrapped(entry.Details);
            }
        }

        ImGui.PopID();
    }

    private void DrawActivityJournalEntry(ActivityJournalEntry entry)
    {
        var headerColor = GetActivityOriginColor(entry.Origin);
        var originLabel = entry.Origin switch
        {
            ActivityJournalOrigin.Manual => "Manual",
            ActivityJournalOrigin.Automated => "Automated",
            _ => "System",
        };
        var label = $"{entry.TimestampUtc.ToLocalTime():HH:mm:ss} [{originLabel}] {entry.Area}: {TruncateText(entry.Action, 110)}";

        ImGui.PushID($"activity-{entry.Id}");
        ImGui.PushStyleColor(ImGuiCol.Header, BuildHeaderColor(headerColor, 0.24f));
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, BuildHeaderColor(headerColor, 0.34f));
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, BuildHeaderColor(headerColor, 0.42f));
        var isOpen = ImGui.CollapsingHeader(label, ImGuiTreeNodeFlags.SpanAvailWidth);
        ImGui.PopStyleColor(3);

        if (isOpen)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"When: {entry.TimestampUtc.ToLocalTime():G}");
            if (!string.IsNullOrWhiteSpace(entry.FateName))
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"FATE: {entry.FateName}");
            }

            if (!string.IsNullOrWhiteSpace(entry.FateKey))
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Key: {entry.FateKey}");
            }

            if (!string.IsNullOrWhiteSpace(entry.Detail))
            {
                ImGui.Spacing();
                ImGui.TextWrapped(entry.Detail);
            }
        }

        ImGui.PopID();
    }

    private void ReportRuntimeWarning(string source, string message, Exception? exception = null, string? details = null, bool showToast = false)
    {
        this.diagnostics.ReportWarning(source, message, exception, details, showToast, mirrorToExternalLog: true);
        this.AppendOverlayDiagnosticLog(RuntimeDiagnosticSeverity.Warning, source, message, details ?? exception?.Message);
    }

    private void ReportRuntimeError(string source, string message, Exception exception, bool showToast = true)
    {
        this.diagnostics.ReportError(source, message, exception, enqueueToast: showToast, mirrorToExternalLog: true);
        this.AppendOverlayDiagnosticLog(RuntimeDiagnosticSeverity.Error, source, message, exception.Message);
    }

    private static bool ShouldCaptureStatusDiagnostic(Vector4 color)
        => color.X >= 0.9f && color.Y <= 0.5f && color.Z <= 0.5f;

    private static Vector4 GetDiagnosticSeverityColor(RuntimeDiagnosticSeverity severity)
        => severity switch
        {
            RuntimeDiagnosticSeverity.Error => new Vector4(0.92f, 0.42f, 0.42f, 1f),
            RuntimeDiagnosticSeverity.Warning => new Vector4(0.95f, 0.78f, 0.34f, 1f),
            _ => new Vector4(0.44f, 0.86f, 0.58f, 1f),
        };

    private static Vector4 GetActivityOriginColor(ActivityJournalOrigin origin)
        => origin switch
        {
            ActivityJournalOrigin.Manual => new Vector4(0.52f, 0.82f, 0.95f, 1f),
            ActivityJournalOrigin.Automated => new Vector4(0.95f, 0.78f, 0.34f, 1f),
            _ => new Vector4(0.68f, 0.68f, 0.74f, 1f),
        };

    private static string GetDiagnosticSeverityLabel(RuntimeDiagnosticSeverity severity)
        => severity switch
        {
            RuntimeDiagnosticSeverity.Error => "Error",
            RuntimeDiagnosticSeverity.Warning => "Warning",
            _ => "Info",
        };

    private static Vector4 BuildHeaderColor(Vector4 baseColor, float alpha)
        => new(baseColor.X, baseColor.Y, baseColor.Z, alpha);

    private static string TruncateText(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length <= maxLength)
        {
            return value ?? string.Empty;
        }

        return value[..Math.Max(0, maxLength - 3)] + "...";
    }

    private bool ShouldRenderActivityEntry(ActivityJournalEntry entry)
        => entry.Origin switch
        {
            ActivityJournalOrigin.Manual => this.showManualActivityEntries,
            ActivityJournalOrigin.Automated => this.showAutomatedActivityEntries,
            _ => this.showSystemActivityEntries,
        };

    private string BuildDiagnosticClipboardText(RuntimeDiagnosticEntry entry)
    {
        var lines = new List<string>
        {
            $"Severity: {GetDiagnosticSeverityLabel(entry.Severity)}",
            $"Source: {entry.Source}",
            $"Message: {entry.Message}",
            $"First seen: {entry.FirstSeenUtc:O}",
            $"Last seen: {entry.LastSeenUtc:O}",
            $"Occurrences: {entry.Count}",
        };

        if (!string.IsNullOrWhiteSpace(entry.Details))
        {
            lines.Add(string.Empty);
            lines.Add(entry.Details);
        }

        return string.Join(Environment.NewLine, lines);
    }

    private string? BuildDiagnosticStatusLine(RuntimeDiagnosticSummary summary)
    {
        if (summary.LatestEntry is null)
        {
            return null;
        }

        return TruncateText($"Latest: {summary.LatestEntry.Source}: {summary.LatestEntry.Message}", 110);
    }
}
