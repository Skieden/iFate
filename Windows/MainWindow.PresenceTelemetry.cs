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

    public void BindPresenceTelemetryService(PresenceTelemetryService presenceTelemetryService)
    {
        this.presenceTelemetryService = presenceTelemetryService;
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
            ?? this.activeArrival?.FateKey
            ?? this.activeRoute?.FateKey
            ?? this.pendingFateChainContinuation?.FateKey
            ?? selectedFate?.Key
            ?? string.Empty;
        var activeFateName = this.activeFateInteraction?.FateName
            ?? this.activeArrival?.FateName
            ?? this.activeRoute?.FateName
            ?? this.pendingFateChainContinuation?.FateName
            ?? selectedFate?.Name
            ?? string.Empty;

        var mapId = 0u;
        float? mapX = null;
        float? mapY = null;
        if (this.TryBuildMapLink(territoryTypeRowId, localPlayer.Position, out var resolvedMapId, out var mapCoordinates, out _))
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

        ImGui.InputText("Collector shared secret", ref this.presenceTelemetrySharedSecretDraft, 160, ImGuiInputTextFlags.Password);
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            var trimmed = this.presenceTelemetrySharedSecretDraft.Trim();
            if (!string.Equals(this.configuration.PresenceTelemetrySharedSecret, trimmed, StringComparison.Ordinal))
            {
                var previousValue = string.IsNullOrWhiteSpace(this.configuration.PresenceTelemetrySharedSecret) ? "<empty>" : "<set>";
                this.configuration.PresenceTelemetrySharedSecret = trimmed;
                this.presenceTelemetrySharedSecretDraft = trimmed;
                this.configuration.Save();
                this.RecordSettingChange("Collector shared secret", previousValue, string.IsNullOrWhiteSpace(trimmed) ? "<empty>" : "<set>", "Presence telemetry");
            }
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