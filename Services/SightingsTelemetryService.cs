using System.Collections.Concurrent;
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

    private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(5);

    private static readonly JsonSerializerOptions QueueJsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly Configuration configuration;
    private readonly IPluginLog pluginLog;
    private readonly ActivityJournal activityJournal;
    private readonly HttpClient httpClient = new() { Timeout = TimeSpan.FromSeconds(8) };
    private readonly ConcurrentQueue<QueuedItem> queue = new();
    private readonly CancellationTokenSource queueCts = new();
    private readonly Task flushWorker;
    private int queuedCount;
    private int flushLock;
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

        if (!this.TryPersistQueuedPayload(payload, out var filePath, out var persistError)
            && persistError is not null)
        {
            this.pluginLog.Warning(persistError, "Failed to persist sighting to disk; will keep in-memory only: {Message}", persistError.Message);
        }

        this.queue.Enqueue(new QueuedItem(payload, filePath));
        Interlocked.Increment(ref this.queuedCount);

        // If queue exceeds threshold, trigger a background flush.
        if (Interlocked.CompareExchange(ref this.queuedCount, 0, 0) >= FlushThreshold)
        {
            _ = Task.Run(() => this.FlushBatchAsync(this.queueCts.Token));
        }
    }

    public int GetQueueLength()
        => Interlocked.CompareExchange(ref this.queuedCount, 0, 0);

    public int GetFlushThreshold()
        => FlushThreshold;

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

                    this.queue.Enqueue(new QueuedItem(payload, file));
                    Interlocked.Increment(ref this.queuedCount);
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
            try
            {
                await this.FlushBatchAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch
            {
            }
        }
    }

    private async Task FlushBatchAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.CompareExchange(ref this.flushLock, 1, 0) != 0)
        {
            return;
        }

        try
        {
            if (!this.configuration.EnableSightingsTelemetry)
            {
                return;
            }

            var batch = new List<QueuedItem>();
            for (var i = 0; i < FlushThreshold; i++)
            {
                if (this.queue.TryDequeue(out var item))
                {
                    batch.Add(item);
                    Interlocked.Decrement(ref this.queuedCount);
                }
                else
                {
                    break;
                }
            }

            if (batch.Count == 0)
            {
                return;
            }

            foreach (var queued in batch)
            {
                try
                {
                    var published = await this.PublishSightingAsync(queued.Payload, cancellationToken).ConfigureAwait(false);
                    if (!published)
                    {
                        this.RequeueFailedItem(queued);
                        continue;
                    }

                    // On success, remove persisted file if present
                    if (!string.IsNullOrWhiteSpace(queued.FilePath))
                    {
                        TryDeleteFile(queued.FilePath);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    // Re-enqueue if cancellation occurred to avoid losing the item
                    this.RequeueFailedItem(queued);

                    throw;
                }
                catch (Exception ex)
                {
                    this.pluginLog.Warning(ex, "Sightings telemetry batch item failed: {Message}", ex.Message);

                    this.RequeueFailedItem(queued);
                }
            }
        }
        finally
        {
            Interlocked.Exchange(ref this.flushLock, 0);
        }
    }

    private void RequeueFailedItem(QueuedItem queued)
    {
        if (!string.IsNullOrWhiteSpace(queued.FilePath))
        {
            this.queue.Enqueue(queued);
            Interlocked.Increment(ref this.queuedCount);
            return;
        }

        var requeued = this.TryPersistQueuedPayload(queued.Payload, out var persistedPath, out _)
            ? new QueuedItem(queued.Payload, persistedPath)
            : queued;

        this.queue.Enqueue(requeued);
        Interlocked.Increment(ref this.queuedCount);
    }

    private bool TryPersistQueuedPayload(SightingPayload payload, out string? filePath, out Exception? error)
    {
        filePath = null;
        error = null;

        try
        {
            Directory.CreateDirectory(this.queueDirectory);
            filePath = Path.Combine(this.queueDirectory, $"{DateTime.UtcNow:yyyyMMddHHmmssfff}_{Guid.NewGuid():N}.json");
            WriteQueueFile(filePath, JsonSerializer.Serialize(payload, QueueJsonOptions));
            return true;
        }
        catch (Exception ex)
        {
            filePath = null;
            error = ex;
            return false;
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
                this.flushWorker?.Wait(TimeSpan.FromSeconds(5));
            }
            catch { }
        }
        catch { }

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

    private sealed class QueuedItem
    {
        public SightingPayload Payload { get; }

        public string? FilePath { get; }

        public QueuedItem(SightingPayload payload, string? filePath)
        {
            this.Payload = payload;
            this.FilePath = filePath;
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
}
