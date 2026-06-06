using System.IO;
using System.Linq;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin.Services;

namespace iFate.Services;

public sealed class SightingsTelemetryService : IDisposable
{
    private const int FlushThreshold = 8;
    private static readonly TimeSpan ShutdownWait = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(5);

    private static readonly JsonSerializerOptions QueueJsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly Configuration configuration;
    private readonly IPluginLog pluginLog;
    private readonly ActivityJournal activityJournal;
    private readonly HttpClient httpClient = new() { Timeout = TimeSpan.FromSeconds(8) };
    private readonly SightingsQueueProcessor<SightingPayload> queueProcessor;
    private readonly CancellationTokenSource queueCts = new();
    private readonly Task flushWorker;
    private DateTime lastFlushAttemptUtc = DateTime.MinValue;
    private DateTime lastFlushSuccessUtc = DateTime.MinValue;
    private string? lastFlushError;
    private bool disposed;
    private readonly string queueDirectory;

    public SightingsTelemetryService(Configuration configuration, IPluginLog pluginLog, ActivityJournal activityJournal)
    {
        this.configuration = configuration;
        this.pluginLog = pluginLog;
        this.activityJournal = activityJournal;
        var configDir = Path.GetDirectoryName(this.activityJournal.LogFilePath) ?? Environment.CurrentDirectory;
        this.queueDirectory = Path.Combine(configDir, "sightings-queue");

        try
        {
            Directory.CreateDirectory(this.queueDirectory);
        }
        catch
        {
        }

        this.queueProcessor = new SightingsQueueProcessor<SightingPayload>(
            FlushThreshold,
            this.PublishSightingAsync,
            this.TryPersistQueuedPayload,
            TryDeleteFile,
            ex => this.pluginLog.Warning(ex, "Sightings telemetry batch item failed: {Message}", ex.Message));

        this.LoadQueueFromDisk();
        this.flushWorker = Task.Run(() => this.RunFlushLoopAsync(this.queueCts.Token));
    }

    public async Task<bool> PublishSightingAsync(SightingPayload payload, CancellationToken cancellationToken = default)
    {
        var endpoint = PresenceTelemetryService.NormalizeCollectorEndpoint(this.configuration.SightingsTelemetryEndpoint);
        if (string.IsNullOrWhiteSpace(endpoint) || !this.configuration.EnableSightingsTelemetry)
        {
            return false;
        }

        var sharedSecret = string.Empty;
        try
        {
            sharedSecret = this.configuration.GetDecryptedSightingsTelemetrySharedSecret()?.Trim() ?? string.Empty;
        }
        catch
        {
            sharedSecret = string.Empty;
        }
        const int MaxAttempts = 3;
        var delayMs = 250;

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint + "/api/sightings")
            {
                Content = JsonContent.Create(payload),
            };

            if (!string.IsNullOrWhiteSpace(sharedSecret))
            {
                request.Headers.Add("X-iFate-Shared-Secret", sharedSecret);
            }

            try
            {
                using var response = await this.httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    this.activityJournal.Record(ActivityJournalOrigin.System, "Sightings telemetry", "Published sighting", payload.FateName, payload.FateKey);
                    return true;
                }

                var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                var summary = $"Sightings collector rejected with {(int)response.StatusCode} {response.ReasonPhrase}";
                this.pluginLog.Warning("{Summary}: {Body}", summary, string.IsNullOrWhiteSpace(body) ? string.Empty : body);
                this.activityJournal.Record(ActivityJournalOrigin.System, "Sightings telemetry", "Publish failed", summary, payload.FateKey, payload.FateName);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                this.pluginLog.Warning(ex, "Sightings telemetry publish failed (attempt {Attempt}): {Message}", attempt, ex.Message);
                this.activityJournal.Record(ActivityJournalOrigin.System, "Sightings telemetry", "Publish failed", ex.Message, payload.FateKey, payload.FateName);
            }

            if (attempt == MaxAttempts)
            {
                break;
            }

            try
            {
                var jitter = Random.Shared.Next(50, 200);
                await Task.Delay(delayMs + jitter, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            delayMs *= 2;
        }

        this.pluginLog.Warning("Sightings telemetry: exhausted retries for {FateKey}", payload.FateKey);
        return false;
    }

    public void EnqueueSighting(SightingPayload payload)
    {
        if (payload is null)
        {
            return;
        }

        if (!this.configuration.EnableSightingsTelemetry)
        {
            return;
        }

        if (!this.queueProcessor.Enqueue(payload, out var persistError)
            && persistError is not null)
        {
            this.pluginLog.Warning(persistError, "Failed to persist sighting to disk; will keep in-memory only: {Message}", persistError.Message);
        }

        // If queue exceeds threshold, trigger a background flush.
        if (this.queueProcessor.QueueLength >= FlushThreshold)
        {
            _ = Task.Run(() => this.FlushBatchAsync(this.queueCts.Token));
        }
    }

    public int GetQueueLength()
        => this.queueProcessor.QueueLength;

    public int GetFlushThreshold()
        => FlushThreshold;

    public SightingsFlushStatus GetFlushStatus()
    {
        var metrics = this.queueProcessor.GetMetrics();
        return new(
            this.GetQueueLength(),
            this.GetFlushThreshold(),
            this.queueProcessor.FlushInProgress,
            this.lastFlushAttemptUtc,
            this.lastFlushSuccessUtc,
            this.lastFlushError,
            metrics.TotalEnqueued,
            metrics.TotalPublishFailures,
            metrics.TotalRequeues,
            metrics.TotalPersistFailures);
    }

    public Task TriggerFlushAsync()
        => Task.Run(() => this.FlushBatchAsync(CancellationToken.None));

    private void LoadQueueFromDisk()
    {
        try
        {
            if (!Directory.Exists(this.queueDirectory))
            {
                return;
            }

            var files = Directory.EnumerateFiles(this.queueDirectory, "*.json").OrderBy(f => f);
            foreach (var file in files)
            {
                try
                {
                    if (!TryReadQueuedPayload(File.ReadAllText(file), out var payload))
                    {
                        TryDeleteFile(file);
                        continue;
                    }

                    this.queueProcessor.EnqueueRecovered(payload, file);
                }
                catch (Exception ex)
                {
                    this.pluginLog.Warning(ex, "Failed to load queued sighting {Path}: {Message}", file, ex.Message);
                }
            }
        }
        catch (Exception ex)
        {
            this.pluginLog.Warning(ex, "Failed to initialize sightings queue directory: {Message}", ex.Message);
        }
    }

    private async Task RunFlushLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(FlushInterval, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                try
                {
                    await this.FlushBatchAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    this.pluginLog.Warning(ex, "Sightings telemetry flush loop error: {Message}", ex.Message);
                }
            }
        }
        finally
        {
            // Queued sightings are persisted before enqueue. Do not perform an unbounded final HTTP flush during plugin unload.
        }
    }

    private async Task FlushBatchAsync(CancellationToken cancellationToken)
    {
        try
        {
            this.lastFlushAttemptUtc = DateTime.UtcNow;
            if (!this.configuration.EnableSightingsTelemetry)
            {
                return;
            }

            await this.queueProcessor.FlushBatchAsync(cancellationToken).ConfigureAwait(false);

            this.lastFlushSuccessUtc = DateTime.UtcNow;
            this.lastFlushError = null;
        }
        catch (Exception ex)
        {
            this.lastFlushError = ex.Message;
            throw;
        }
    }

    private (bool Persisted, string? FilePath, Exception? Error) TryPersistQueuedPayload(SightingPayload payload)
    {
        try
        {
            Directory.CreateDirectory(this.queueDirectory);
            var filePath = Path.Combine(this.queueDirectory, $"{DateTime.UtcNow:yyyyMMddHHmmssfff}_{Guid.NewGuid():N}.json");
            WriteQueueFile(filePath, JsonSerializer.Serialize(payload, QueueJsonOptions));
            return (true, filePath, null);
        }
        catch (Exception ex)
        {
            return (false, null, ex);
        }
    }

    private static void WriteQueueFile(string filePath, string json)
    {
        var encrypted = EncryptJson(json);
        File.WriteAllText(filePath, string.IsNullOrWhiteSpace(encrypted) ? json : encrypted);
    }

    private static bool TryReadQueuedPayload(string text, out SightingPayload payload)
    {
        if (TryDecryptJson(text, out var decrypted)
            && TryDeserializePayload(decrypted, out payload))
        {
            return true;
        }

        return TryDeserializePayload(text, out payload);
    }

    private static bool TryDeserializePayload(string json, out SightingPayload payload)
    {
        try
        {
            var parsed = JsonSerializer.Deserialize<SightingPayload>(json);
            if (parsed is null)
            {
                payload = new SightingPayload();
                return false;
            }

            payload = parsed;
            return true;
        }
        catch
        {
            payload = new SightingPayload();
            return false;
        }
    }

    private static void TryDeleteFile(string filePath)
    {
        try
        {
            File.Delete(filePath);
        }
        catch
        {
        }
    }

    public void Dispose()
    {
        if (this.disposed)
        {
            return;
        }

        this.disposed = true;
        try
        {
            this.queueCts.Cancel();
            try
            {
                if (!this.flushWorker.Wait(ShutdownWait))
                {
                    this.pluginLog.Warning("Sightings telemetry worker did not stop within {TimeoutMs}ms; queued payloads remain persisted for the next load.", ShutdownWait.TotalMilliseconds);
                }
            }
            catch (Exception ex)
            {
                this.pluginLog.Warning(ex, "Sightings telemetry worker shutdown wait failed.");
            }
        }
        catch (Exception ex)
        {
            this.pluginLog.Warning(ex, "Sightings telemetry shutdown failed.");
        }

        this.httpClient.Dispose();
        this.queueCts.Dispose();
    }

    private static string EncryptJson(string json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return string.Empty;
        }

        try
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(protectedBytes);
        }
        catch
        {
            return string.Empty;
        }
    }

    private static bool TryDecryptJson(string text, out string json)
    {
        json = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        try
        {
            var protectedBytes = Convert.FromBase64String(text);
            var bytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
            json = Encoding.UTF8.GetString(bytes);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public sealed class SightingPayload
    {
        public string ClientId { get; init; } = string.Empty;
        public DateTime TimestampUtc { get; init; }
        public string Source { get; init; } = string.Empty;
        public string Sender { get; init; } = string.Empty;
        public string FateName { get; init; } = string.Empty;
        public string FateKey { get; init; } = string.Empty;
        public uint TerritoryTypeRowId { get; init; }
        public string ZoneName { get; init; } = string.Empty;
        public uint MapId { get; init; }
        public float? MapX { get; init; }
        public float? MapY { get; init; }
        public string DetailLabel { get; init; } = string.Empty;
        public string StateLabel { get; init; } = string.Empty;
        public float ProgressPercent { get; init; }
        public long TimeRemainingSeconds { get; init; }
    }

    public readonly record struct SightingsFlushStatus(
        int QueueLength,
        int FlushThreshold,
        bool FlushInProgress,
        DateTime LastFlushAttemptUtc,
        DateTime LastFlushSuccessUtc,
        string? LastFlushError,
        long TotalEnqueued,
        long TotalPublishFailures,
        long TotalRequeues,
        long TotalPersistFailures);
}
