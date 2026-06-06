using System.Numerics;
using Dalamud.Bindings.ImGui;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private PresenceTelemetryService? presenceTelemetryService;
    private PresenceTelemetrySnapshot? latestPresenceTelemetrySnapshot;
    private string presenceTelemetryEndpointDraft = string.Empty;
    private string presenceTelemetrySharedSecretDraft = string.Empty;
    internal SightingsTelemetryService? sightingsTelemetryService;
    private string sightingsTelemetryEndpointDraft = string.Empty;
    private string sightingsTelemetrySharedSecretDraft = string.Empty;

    public void BindPresenceTelemetryService(PresenceTelemetryService presenceTelemetryService)
    {
        this.presenceTelemetryService = presenceTelemetryService;
    }

    public void BindSightingsTelemetryService(SightingsTelemetryService sightingsTelemetryService)
    {
        this.sightingsTelemetryService = sightingsTelemetryService;
    }

    internal PresenceTelemetrySnapshot? GetPresenceTelemetrySnapshot()
        => this.latestPresenceTelemetrySnapshot;

    private void UpdatePresenceTelemetrySnapshot()
    {
        if (!this.clientState.IsLoggedIn || !this.playerState.IsLoaded || this.objectTable.LocalPlayer is not { } localPlayer)
        {
            this.latestPresenceTelemetrySnapshot = null;
            return;
        }

        var territoryTypeRowId = this.clientState.TerritoryType;
        var zoneName = this.GetZoneName(territoryTypeRowId) ?? $"Territory {territoryTypeRowId}";
        var worldName = localPlayer.CurrentWorld.ValueNullable?.Name.ToString() ?? $"World {this.playerState.CurrentWorld.RowId}";
        var selectedFate = this.GetSelectedFate();
        var activeFateKey = this.activeFateInteraction?.FateKey
            ?? this.MovementAutomation.activeArrival?.FateKey
            ?? this.MovementAutomation.activeRoute?.FateKey
            ?? this.pendingFateChainContinuation?.FateKey
            ?? selectedFate?.Key
            ?? string.Empty;
        var activeFateName = this.activeFateInteraction?.FateName
            ?? this.MovementAutomation.activeArrival?.FateName
            ?? this.MovementAutomation.activeRoute?.FateName
            ?? this.pendingFateChainContinuation?.FateName
            ?? selectedFate?.Name
            ?? string.Empty;

        var mapId = 0u;
        float? mapX = null;
        float? mapY = null;
        if (this.Sightings.TryBuildMapLink(territoryTypeRowId, localPlayer.Position, out var resolvedMapId, out var mapCoordinates, out _))
        {
            mapId = resolvedMapId;
            mapX = MathF.Round(mapCoordinates.X, 1);
            mapY = MathF.Round(mapCoordinates.Y, 1);
        }

        var statusLabel = string.IsNullOrWhiteSpace(this.automationStage.Label) ? "Idle" : this.automationStage.Label;
        var statusDetail = !string.IsNullOrWhiteSpace(this.routeActionStatus)
            ? this.routeActionStatus!
            : this.automationStage.Detail;
        this.latestPresenceTelemetrySnapshot = new PresenceTelemetrySnapshot
        {
            ClientId = this.configuration.PresenceTelemetryInstallationId,
            PluginVersion = this.buildVersion,
            CapturedUtc = DateTime.UtcNow,
            WorldId = this.playerState.CurrentWorld.RowId,
            WorldName = worldName,
            TerritoryTypeRowId = territoryTypeRowId,
            ZoneName = zoneName,
            Instance = (int)this.clientState.Instance,
            MapId = mapId,
            MapX = mapX,
            MapY = mapY,
            PositionX = localPlayer.Position.X,
            PositionY = localPlayer.Position.Y,
            PositionZ = localPlayer.Position.Z,
            StatusLabel = statusLabel,
            StatusDetail = statusDetail,
            FateKey = activeFateKey,
            FateName = activeFateName,
            ContinuousFarmingEnabled = this.configuration.EnableContinuousFateAutomation,
            VisibleFateCount = this.visibleFates.Count,
        };
    }

    private void DrawPresenceTelemetrySettings()
    {
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Presence telemetry");

        var enableTelemetry = this.configuration.EnablePresenceTelemetry;
        if (ImGui.Checkbox("Publish anonymous live presence to a collector", ref enableTelemetry))
        {
            var previousValue = this.configuration.EnablePresenceTelemetry;
            this.configuration.EnablePresenceTelemetry = enableTelemetry;
            this.configuration.Save();
            this.RecordSettingChange("Presence telemetry", previousValue, enableTelemetry, "Presence telemetry");
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "Opt-in only. iFate sends an anonymous install heartbeat so your collector dashboard can show active users, zones, map coordinates, and automation status in real time.");

        ImGui.InputText("Collector URL", ref this.presenceTelemetryEndpointDraft, 220);
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            var normalized = PresenceTelemetryService.NormalizeCollectorEndpoint(this.presenceTelemetryEndpointDraft);
            if (!string.Equals(this.configuration.PresenceTelemetryEndpoint, normalized, StringComparison.Ordinal))
            {
                var previousValue = this.configuration.PresenceTelemetryEndpoint;
                this.configuration.PresenceTelemetryEndpoint = normalized;
                this.presenceTelemetryEndpointDraft = normalized;
                this.configuration.Save();
                this.RecordSettingChange("Collector URL", previousValue, normalized, "Presence telemetry");
            }
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Sightings telemetry (Sonar relay export)");

        var enableSightings = this.configuration.EnableSightingsTelemetry;
        if (ImGui.Checkbox("Export Sonar relay sightings to a collector", ref enableSightings))
        {
            var previousValue = this.configuration.EnableSightingsTelemetry;
            this.configuration.EnableSightingsTelemetry = enableSightings;
            this.configuration.Save();
            this.RecordSettingChange("Sightings telemetry", previousValue, enableSightings, "Sightings telemetry");
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "Opt-in only. When enabled, iFate will forward Sonar relay sighting messages to the configured collector endpoint.");

        ImGui.InputText("Sightings collector URL", ref this.sightingsTelemetryEndpointDraft, 220);
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            var normalized = PresenceTelemetryService.NormalizeCollectorEndpoint(this.sightingsTelemetryEndpointDraft);
            if (!string.Equals(this.configuration.SightingsTelemetryEndpoint, normalized, StringComparison.Ordinal))
            {
                var previousValue = this.configuration.SightingsTelemetryEndpoint;
                this.configuration.SightingsTelemetryEndpoint = normalized;
                this.sightingsTelemetryEndpointDraft = normalized;
                this.configuration.Save();
                this.RecordSettingChange("Sightings collector URL", previousValue, normalized, "Sightings telemetry");
            }
        }

        ImGui.InputText("Sightings collector shared secret", ref this.sightingsTelemetrySharedSecretDraft, 160, ImGuiInputTextFlags.Password);
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            var trimmed = this.sightingsTelemetrySharedSecretDraft.Trim();
            var previousValue = string.IsNullOrWhiteSpace(this.configuration.GetDecryptedSightingsTelemetrySharedSecret()) ? "<empty>" : "<set>";
            this.configuration.SetSightingsTelemetrySharedSecretPlaintext(trimmed);
            this.sightingsTelemetrySharedSecretDraft = this.configuration.GetDecryptedSightingsTelemetrySharedSecret();
            this.RecordSettingChange("Sightings collector shared secret", previousValue, string.IsNullOrWhiteSpace(trimmed) ? "<empty>" : "<set>", "Sightings telemetry");
        }

        ImGui.InputText("Collector shared secret", ref this.presenceTelemetrySharedSecretDraft, 160, ImGuiInputTextFlags.Password);
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            var trimmed = this.presenceTelemetrySharedSecretDraft.Trim();
            var previousValue = string.IsNullOrWhiteSpace(this.configuration.GetDecryptedPresenceTelemetrySharedSecret()) ? "<empty>" : "<set>";
            this.configuration.SetPresenceTelemetrySharedSecretPlaintext(trimmed);
            this.presenceTelemetrySharedSecretDraft = this.configuration.GetDecryptedPresenceTelemetrySharedSecret();
            this.RecordSettingChange("Collector shared secret", previousValue, string.IsNullOrWhiteSpace(trimmed) ? "<empty>" : "<set>", "Presence telemetry");
        }

        var heartbeatSeconds = Math.Clamp(this.configuration.PresenceTelemetryHeartbeatSeconds, 10, 300);
        if (ImGui.SliderInt("Heartbeat interval (seconds)", ref heartbeatSeconds, 10, 300))
        {
            var previousValue = this.configuration.PresenceTelemetryHeartbeatSeconds;
            this.configuration.PresenceTelemetryHeartbeatSeconds = Math.Clamp(heartbeatSeconds, 10, 300);
            this.configuration.Save();
            this.RecordSettingChange("Heartbeat interval", previousValue, this.configuration.PresenceTelemetryHeartbeatSeconds, "Presence telemetry");
        }

        var shareWorldCoordinates = this.configuration.PresenceTelemetryShareWorldCoordinates;
        if (ImGui.Checkbox("Include exact world coordinates", ref shareWorldCoordinates))
        {
            var previousValue = this.configuration.PresenceTelemetryShareWorldCoordinates;
            this.configuration.PresenceTelemetryShareWorldCoordinates = shareWorldCoordinates;
            this.configuration.Save();
            this.RecordSettingChange("Share world coordinates", previousValue, shareWorldCoordinates, "Presence telemetry");
        }

        var installIdShort = PresenceTelemetryService.GetShortClientId(this.configuration.PresenceTelemetryInstallationId);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Anonymous install id: {installIdShort}");
        if (ImGui.SmallButton("Copy dashboard URL") && !string.IsNullOrWhiteSpace(this.configuration.PresenceTelemetryEndpoint))
        {
            ImGui.SetClipboardText(PresenceTelemetryService.BuildDashboardUrl(this.configuration.PresenceTelemetryEndpoint));
            this.RecordManualActivity("Presence telemetry", "Copied collector dashboard URL", this.configuration.PresenceTelemetryEndpoint);
        }
        ImGui.SameLine();
        if (ImGui.SmallButton("Copy install id"))
        {
            ImGui.SetClipboardText(this.configuration.PresenceTelemetryInstallationId);
            this.RecordManualActivity("Presence telemetry", "Copied anonymous install id", installIdShort);
        }

        if (this.presenceTelemetryService is { } service)
        {
            var status = service.GetStatus();
            var statusColor = status.PublishedOnline
                ? new Vector4(0.44f, 0.86f, 0.58f, 1f)
                : status.Enabled && status.CollectorConfigured
                    ? new Vector4(0.92f, 0.76f, 0.38f, 1f)
                    : new Vector4(0.68f, 0.68f, 0.74f, 1f);
            if (!string.IsNullOrWhiteSpace(status.LastError))
            {
                statusColor = new Vector4(0.92f, 0.42f, 0.42f, 1f);
            }

            if (this.sightingsTelemetryService is { } svc)
            {
                try
                {
                    var queued = svc.GetQueueLength();
                    var threshold = svc.GetFlushThreshold();
                    var queueColor = queued == 0
                        ? new Vector4(0.44f, 0.86f, 0.58f, 1f)
                        : queued < threshold
                            ? new Vector4(0.92f, 0.76f, 0.38f, 1f)
                            : new Vector4(0.92f, 0.42f, 0.42f, 1f);

                    ImGui.TextColored(queueColor, $"Sightings queue: {queued} item{(queued == 1 ? string.Empty : "s")} ");
                    ImGui.SameLine();
                    if (ImGui.SmallButton("Flush now"))
                    {
                        try
                        {
                            _ = svc.TriggerFlushAsync();
                        }
                        catch (Exception ex)
                        {
                            this.pluginLog.Warning(ex, "Manual sightings flush failed: {Message}", ex.Message);
                        }
                    }
                }
                catch (Exception ex)
                {
                    this.pluginLog.Warning(ex, "Failed to read sightings queue status: {Message}", ex.Message);
                }
            }

            ImGui.TextColored(statusColor, status.Status);

            var snapshot = status.LastSnapshot;
            if (snapshot is not null)
            {
                var mapLabel = snapshot.MapX.HasValue && snapshot.MapY.HasValue
                    ? $"Map {snapshot.MapX:0.0}, {snapshot.MapY:0.0}"
                    : "Map unavailable";
                ImGui.TextColored(
                    new Vector4(0.68f, 0.68f, 0.74f, 1f),
                    $"Last local snapshot: {snapshot.ZoneName}  |  {mapLabel}  |  {snapshot.StatusLabel}");
            }

            if (status.LastSuccessUtc is { } lastSuccessUtc)
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Last accepted heartbeat: {FormatPresenceTelemetryAge(lastSuccessUtc)} ago.");
            }
            else if (status.LastAttemptUtc is { } lastAttemptUtc)
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Last heartbeat attempt: {FormatPresenceTelemetryAge(lastAttemptUtc)} ago.");
            }

            if (!string.IsNullOrWhiteSpace(status.LastError))
            {
                ImGui.TextColored(new Vector4(0.92f, 0.42f, 0.42f, 1f), status.LastError);
            }
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "On-disk telemetry");

        var encryptOnDisk = this.configuration.EncryptOnDiskTelemetry;
        if (ImGui.Checkbox("Enable on-disk telemetry encryption (master)", ref encryptOnDisk))
        {
            var previousValue = this.configuration.EncryptOnDiskTelemetry;
            this.configuration.EncryptOnDiskTelemetry = encryptOnDisk;
            this.configuration.Save();
            this.RecordSettingChange("Encrypt on-disk telemetry", previousValue, encryptOnDisk, "Telemetry");
        }

        var encryptActivity = this.configuration.EncryptActivityJournal;
        if (ImGui.Checkbox("Encrypt activity journal on disk", ref encryptActivity))
        {
            var previousValue = this.configuration.EncryptActivityJournal;
            this.configuration.EncryptActivityJournal = encryptActivity;
            this.configuration.Save();
            this.RecordSettingChange("Encrypt activity journal", previousValue, encryptActivity, "Telemetry");
            if (encryptActivity && this.activityJournal is { } aj)
            {
                try { aj.MigrateToEncrypted(); } catch { }
            }
        }

        var encryptCombat = this.configuration.EncryptCombatTelemetry;
        if (ImGui.Checkbox("Encrypt combat telemetry on disk", ref encryptCombat))
        {
            var previousValue = this.configuration.EncryptCombatTelemetry;
            this.configuration.EncryptCombatTelemetry = encryptCombat;
            this.configuration.Save();
            this.RecordSettingChange("Encrypt combat telemetry", previousValue, encryptCombat, "Telemetry");
            if (encryptCombat)
            {
                try { this.combatTelemetryStore.MigrateToEncrypted(this.configuration.EncryptCombatTelemetry, this.configuration.EncryptOnDiskTelemetry); } catch { }
            }
        }

        var retentionHours = this.configuration.ActivityJournalRetentionHours;
        if (ImGui.InputInt("Activity journal retention (hours)", ref retentionHours))
        {
            retentionHours = Math.Clamp(retentionHours, 1, 168);
            var previousValue = this.configuration.ActivityJournalRetentionHours;
            this.configuration.ActivityJournalRetentionHours = retentionHours;
            this.configuration.Save();
            this.RecordSettingChange("Activity journal retention hours", previousValue, retentionHours, "Telemetry");
            if (this.activityJournal is { })
            {
                try { this.activityJournal.SetRetentionHours(retentionHours); } catch { }
            }
        }
    }

    private static string FormatPresenceTelemetryAge(DateTime timestampUtc)
    {
        var elapsed = DateTime.UtcNow - timestampUtc;
        if (elapsed.TotalSeconds < 60d)
        {
            return $"{Math.Max(1, (int)Math.Round(elapsed.TotalSeconds)):0}s";
        }

        if (elapsed.TotalMinutes < 60d)
        {
            return $"{Math.Max(1, (int)Math.Round(elapsed.TotalMinutes)):0}m";
        }

        return $"{Math.Max(1, (int)Math.Round(elapsed.TotalHours)):0}h";
    }
}
