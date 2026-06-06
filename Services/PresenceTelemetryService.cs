using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Dalamud.Plugin.Services;

namespace iFate.Services;

public sealed class PresenceTelemetrySnapshot
{
    public string ClientId { get; init; } = string.Empty;

    public string PluginVersion { get; init; } = string.Empty;

    public DateTime CapturedUtc { get; init; }

    public uint WorldId { get; init; }

    public string WorldName { get; init; } = string.Empty;

    public uint TerritoryTypeRowId { get; init; }

    public string ZoneName { get; init; } = string.Empty;

    public int Instance { get; init; }

    public uint MapId { get; init; }

    public float? MapX { get; init; }

    public float? MapY { get; init; }

    public float PositionX { get; init; }

    public float PositionY { get; init; }

    public float PositionZ { get; init; }

    public string StatusLabel { get; init; } = string.Empty;

    public string StatusDetail { get; init; } = string.Empty;

    public string FateKey { get; init; } = string.Empty;

    public string FateName { get; init; } = string.Empty;

    public bool ContinuousFarmingEnabled { get; init; }

    public int VisibleFateCount { get; init; }
}

public readonly record struct PresenceTelemetryStatus(
    bool Enabled,
    string Endpoint,
    bool CollectorConfigured,
    bool PublishedOnline,
    DateTime? LastAttemptUtc,
    DateTime? LastSuccessUtc,
    string Status,
    string? LastError,
    PresenceTelemetrySnapshot? LastSnapshot);

public sealed class PresenceTelemetryService : IDisposable
{
    private const int PollIntervalSeconds = 5;
    private static readonly TimeSpan ShutdownWait = TimeSpan.FromMilliseconds(750);

    private readonly Configuration configuration;
    private readonly IPluginLog pluginLog;
    private readonly ActivityJournal activityJournal;
    private readonly Func<PresenceTelemetrySnapshot?> snapshotFactory;
    private readonly HttpClient httpClient;
    private readonly CancellationTokenSource disposalTokenSource = new();
    private readonly object gate = new();
    private readonly Task worker;
    private PresenceTelemetryStatus status;
    private DateTime lastAttemptUtc = DateTime.MinValue;
    private DateTime lastSuccessUtc = DateTime.MinValue;
    private DateTime lastHeartbeatUtc = DateTime.MinValue;
    private string publishedEndpoint = string.Empty;
    private string? lastFailureFingerprint;
    private bool publishedOnline;
    private bool disposed;

    public PresenceTelemetryService(
        Configuration configuration,
        IPluginLog pluginLog,
        ActivityJournal activityJournal,
        Func<PresenceTelemetrySnapshot?> snapshotFactory)
    {
        this.configuration = configuration;
        this.pluginLog = pluginLog;
        this.activityJournal = activityJournal;
        this.snapshotFactory = snapshotFactory;
        this.httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8),
        };
        this.status = new PresenceTelemetryStatus(
            configuration.EnablePresenceTelemetry,
            NormalizeCollectorEndpoint(configuration.PresenceTelemetryEndpoint),
            !string.IsNullOrWhiteSpace(configuration.PresenceTelemetryEndpoint),
            false,
            null,
            null,
            configuration.EnablePresenceTelemetry
                ? "Waiting for a logged-in character before publishing presence telemetry."
                : "Presence telemetry is disabled.",
            null,
            null);
        this.worker = Task.Run(this.RunAsync);
    }

    public PresenceTelemetryStatus GetStatus()
    {
        lock (this.gate)
        {
            return this.status;
        }
    }

    public static string NormalizeCollectorEndpoint(string? endpoint)
    {
        var normalized = endpoint?.Trim() ?? string.Empty;
        return normalized.TrimEnd('/');
    }

    public static string BuildDashboardUrl(string? endpoint)
        => NormalizeCollectorEndpoint(endpoint);

    public static string GetShortClientId(string? clientId)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return "unassigned";
        }

        var normalized = clientId.Trim();
        return normalized.Length <= 8 ? normalized : normalized[..8];
    }

    public void Dispose()
    {
        if (this.disposed)
        {
            return;
        }

        this.disposed = true;
        this.disposalTokenSource.Cancel();

        var endpoint = string.IsNullOrWhiteSpace(this.publishedEndpoint)
            ? NormalizeCollectorEndpoint(this.configuration.PresenceTelemetryEndpoint)
            : this.publishedEndpoint;
        if (this.publishedOnline && !string.IsNullOrWhiteSpace(endpoint))
        {
            try
            {
                using var timeout = new CancellationTokenSource(ShutdownWait);
                this.SendOfflineAsync(endpoint, this.configuration.PresenceTelemetryInstallationId, "plugin disposed", timeout.Token).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                this.pluginLog.Warning(ex, "Presence telemetry shutdown could not mark the collector entry offline within {TimeoutMs}ms.", ShutdownWait.TotalMilliseconds);
            }
        }

        try
        {
            if (!this.worker.Wait(ShutdownWait))
            {
                this.pluginLog.Warning("Presence telemetry worker did not stop within {TimeoutMs}ms; continuing plugin unload.", ShutdownWait.TotalMilliseconds);
            }
        }
        catch (Exception ex)
        {
            this.pluginLog.Warning(ex, "Presence telemetry worker shutdown wait failed.");
        }

        this.httpClient.Dispose();
        this.disposalTokenSource.Dispose();
    }

    private async Task RunAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(PollIntervalSeconds));
        while (!this.disposalTokenSource.IsCancellationRequested)
        {
            try
            {
                await this.PollAsync(this.disposalTokenSource.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (this.disposalTokenSource.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                this.RecordFailure($"Worker loop failed: {ex.Message}", ex, endpoint: null, snapshot: null);
            }

            try
            {
                if (!await timer.WaitForNextTickAsync(this.disposalTokenSource.Token).ConfigureAwait(false))
                {
                    break;
                }
            }
            catch (OperationCanceledException) when (this.disposalTokenSource.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task PollAsync(CancellationToken cancellationToken)
    {
        var endpoint = NormalizeCollectorEndpoint(this.configuration.PresenceTelemetryEndpoint);
        var enabled = this.configuration.EnablePresenceTelemetry;
        var collectorConfigured = !string.IsNullOrWhiteSpace(endpoint);
        var heartbeatSeconds = Math.Clamp(this.configuration.PresenceTelemetryHeartbeatSeconds, 10, 300);

        if (!string.IsNullOrWhiteSpace(this.publishedEndpoint)
            && !string.Equals(this.publishedEndpoint, endpoint, StringComparison.Ordinal)
            && this.publishedOnline)
        {
            await this.SendOfflineAsync(this.publishedEndpoint, this.configuration.PresenceTelemetryInstallationId, "collector changed", cancellationToken).ConfigureAwait(false);
            this.publishedOnline = false;
            this.publishedEndpoint = string.Empty;
        }

        if (!enabled || !collectorConfigured)
        {
            if (this.publishedOnline && !string.IsNullOrWhiteSpace(this.publishedEndpoint))
            {
                await this.SendOfflineAsync(this.publishedEndpoint, this.configuration.PresenceTelemetryInstallationId, enabled ? "collector removed" : "telemetry disabled", cancellationToken).ConfigureAwait(false);
                this.publishedOnline = false;
                this.publishedEndpoint = string.Empty;
            }

            this.UpdateStatus(
                enabled,
                endpoint,
                collectorConfigured,
                false,
                enabled
                    ? "Presence telemetry is armed, but no collector URL is configured."
                    : "Presence telemetry is disabled.",
                null,
                snapshot: null);
            return;
        }

        var snapshot = this.snapshotFactory();
        if (snapshot is null)
        {
            if (this.publishedOnline)
            {
                await this.SendOfflineAsync(endpoint, this.configuration.PresenceTelemetryInstallationId, "character unavailable", cancellationToken).ConfigureAwait(false);
                this.publishedOnline = false;
                this.publishedEndpoint = string.Empty;
            }

            this.UpdateStatus(
                enabled,
                endpoint,
                collectorConfigured,
                false,
                "Waiting for a logged-in character before publishing presence telemetry.",
                null,
                snapshot: null);
            return;
        }

        var now = DateTime.UtcNow;
        var due = !this.publishedOnline || (now - this.lastHeartbeatUtc).TotalSeconds >= heartbeatSeconds;
        if (!due)
        {
            var nextHeartbeatInSeconds = Math.Max(1d, heartbeatSeconds - (now - this.lastHeartbeatUtc).TotalSeconds);
            this.UpdateStatus(
                enabled,
                endpoint,
                collectorConfigured,
                this.publishedOnline,
                $"Published to {endpoint}; next heartbeat in {Math.Ceiling(nextHeartbeatInSeconds):0}s.",
                null,
                snapshot);
            return;
        }

        this.lastAttemptUtc = now;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{endpoint}/api/presence/heartbeat")
            {
                Content = JsonContent.Create(this.BuildHeartbeatRequest(snapshot), options: null),
            };
            this.ApplySharedSecretHeader(request);

            using var response = await this.httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                this.RecordFailure(
                    $"Collector rejected heartbeat with {(int)response.StatusCode} {response.ReasonPhrase}",
                    exception: null,
                    endpoint,
                    snapshot,
                    string.IsNullOrWhiteSpace(responseBody) ? null : responseBody.Trim());
                return;
            }

            this.lastHeartbeatUtc = now;
            this.lastSuccessUtc = now;
            this.publishedOnline = true;
            this.publishedEndpoint = endpoint;
            if (!string.IsNullOrWhiteSpace(this.lastFailureFingerprint))
            {
                this.pluginLog.Information("Presence telemetry heartbeat recovered at {Endpoint}.", endpoint);
                this.activityJournal.Record(ActivityJournalOrigin.System, "Presence telemetry", "Heartbeat recovered", endpoint);
                this.lastFailureFingerprint = null;
            }

            this.UpdateStatus(
                enabled,
                endpoint,
                collectorConfigured,
                true,
                $"Presence heartbeat accepted by {endpoint}.",
                null,
                snapshot);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            this.RecordFailure($"Heartbeat request failed: {ex.Message}", ex, endpoint, snapshot);
        }
    }

    private void UpdateStatus(
        bool enabled,
        string endpoint,
        bool collectorConfigured,
        bool publishedOnline,
        string statusMessage,
        string? lastError,
        PresenceTelemetrySnapshot? snapshot)
    {
        DateTime? attempt = this.lastAttemptUtc == DateTime.MinValue ? null : this.lastAttemptUtc;
        DateTime? success = this.lastSuccessUtc == DateTime.MinValue ? null : this.lastSuccessUtc;
        lock (this.gate)
        {
            this.status = new PresenceTelemetryStatus(
                enabled,
                endpoint,
                collectorConfigured,
                publishedOnline,
                attempt,
                success,
                statusMessage,
                lastError,
                snapshot);
        }
    }

    private async Task SendOfflineAsync(string endpoint, string clientId, string reason, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(clientId))
        {
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{endpoint}/api/presence/offline")
        {
            Content = JsonContent.Create(new PresenceOfflineRequest
            {
                ClientId = clientId,
                TimestampUtc = DateTime.UtcNow,
                Reason = reason,
            }, options: null),
        };
        this.ApplySharedSecretHeader(request);

        try
        {
            using var response = await this.httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return;
            }

            this.lastAttemptUtc = DateTime.UtcNow;
            this.lastSuccessUtc = this.lastAttemptUtc;
            this.activityJournal.Record(ActivityJournalOrigin.System, "Presence telemetry", "Marked collector entry offline", reason);
        }
        catch
        {
        }
    }

    private PresenceHeartbeatRequest BuildHeartbeatRequest(PresenceTelemetrySnapshot snapshot)
    {
        var includeWorldCoordinates = this.configuration.PresenceTelemetryShareWorldCoordinates;
        return new PresenceHeartbeatRequest
        {
            ClientId = snapshot.ClientId,
            PluginVersion = snapshot.PluginVersion,
            TimestampUtc = snapshot.CapturedUtc,
            WorldId = snapshot.WorldId,
            WorldName = snapshot.WorldName,
            TerritoryTypeRowId = snapshot.TerritoryTypeRowId,
            ZoneName = snapshot.ZoneName,
            Instance = snapshot.Instance,
            MapId = snapshot.MapId,
            MapX = snapshot.MapX,
            MapY = snapshot.MapY,
            PositionX = includeWorldCoordinates ? MathF.Round(snapshot.PositionX, 1) : null,
            PositionY = includeWorldCoordinates ? MathF.Round(snapshot.PositionY, 1) : null,
            PositionZ = includeWorldCoordinates ? MathF.Round(snapshot.PositionZ, 1) : null,
            StatusLabel = snapshot.StatusLabel,
            StatusDetail = snapshot.StatusDetail,
            FateKey = snapshot.FateKey,
            FateName = snapshot.FateName,
            ContinuousFarmingEnabled = snapshot.ContinuousFarmingEnabled,
            VisibleFateCount = snapshot.VisibleFateCount,
        };
    }

    private void ApplySharedSecretHeader(HttpRequestMessage request)
    {
        try
        {
            var sharedSecret = this.configuration.GetDecryptedPresenceTelemetrySharedSecret()?.Trim();
            if (!string.IsNullOrWhiteSpace(sharedSecret))
            {
                request.Headers.Add("X-iFate-Shared-Secret", sharedSecret);
            }
        }
        catch
        {
            // If DPAPI or header injection fails, do not add the header.
        }
    }

    private void RecordFailure(string summary, Exception? exception, string? endpoint, PresenceTelemetrySnapshot? snapshot, string? detail = null)
    {
        var failureFingerprint = string.IsNullOrWhiteSpace(detail)
            ? summary
            : $"{summary} | {detail}";
        if (!string.Equals(this.lastFailureFingerprint, failureFingerprint, StringComparison.Ordinal))
        {
            if (exception is null)
            {
                this.pluginLog.Warning("Presence telemetry failed: {Summary}", failureFingerprint);
            }
            else
            {
                this.pluginLog.Warning(exception, "Presence telemetry failed: {Summary}", failureFingerprint);
            }

            this.activityJournal.Record(
                ActivityJournalOrigin.System,
                "Presence telemetry",
                "Heartbeat failed",
                failureFingerprint,
                snapshot?.FateKey,
                snapshot?.FateName);
            this.lastFailureFingerprint = failureFingerprint;
        }

        this.publishedOnline = false;
        this.UpdateStatus(
            this.configuration.EnablePresenceTelemetry,
            endpoint ?? NormalizeCollectorEndpoint(this.configuration.PresenceTelemetryEndpoint),
            !string.IsNullOrWhiteSpace(endpoint ?? this.configuration.PresenceTelemetryEndpoint),
            false,
            string.IsNullOrWhiteSpace(detail) ? summary : $"{summary}. {detail}",
            string.IsNullOrWhiteSpace(detail) ? summary : $"{summary}. {detail}",
            snapshot);
    }

    private sealed class PresenceHeartbeatRequest
    {
        public string ClientId { get; init; } = string.Empty;

        public string PluginVersion { get; init; } = string.Empty;

        public DateTime TimestampUtc { get; init; }

        public uint WorldId { get; init; }

        public string WorldName { get; init; } = string.Empty;

        public uint TerritoryTypeRowId { get; init; }

        public string ZoneName { get; init; } = string.Empty;

        public int Instance { get; init; }

        public uint MapId { get; init; }

        public float? MapX { get; init; }

        public float? MapY { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public float? PositionX { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public float? PositionY { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public float? PositionZ { get; init; }

        public string StatusLabel { get; init; } = string.Empty;

        public string StatusDetail { get; init; } = string.Empty;

        public string FateKey { get; init; } = string.Empty;

        public string FateName { get; init; } = string.Empty;

        public bool ContinuousFarmingEnabled { get; init; }

        public int VisibleFateCount { get; init; }
    }

    private sealed class PresenceOfflineRequest
    {
        public string ClientId { get; init; } = string.Empty;

        public DateTime TimestampUtc { get; init; }

        public string Reason { get; init; } = string.Empty;
    }
}
