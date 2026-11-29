using System.Numerics;
using iFate.Services;
using iFate.Services.Combat;
using iFate.Services.Persistence;
using Xunit;

namespace iFate.Tests;

public sealed class AuditContinuationRegressionTests
{
    [Fact]
    public async Task CancellationPreservesCurrentAndUnprocessedSightingsExactlyOnce()
    {
        using var cancellation = new CancellationTokenSource();
        var sent = new List<string>();
        var processor = new SightingsQueueProcessor<string>(8, (payload, token) =>
        {
            if (payload == "second" && !sent.Contains("second"))
            {
                cancellation.Cancel();
                token.ThrowIfCancellationRequested();
            }
            sent.Add(payload);
            return Task.FromResult(true);
        }, _ => (false, null, null), _ => { });
        foreach (var item in new[] { "first", "second", "third" }) processor.Enqueue(item, out _);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => processor.FlushBatchAsync(cancellation.Token));
        Assert.Equal(2, processor.QueueLength);
        Assert.Equal(new[] { "first" }, sent);
        await processor.FlushBatchAsync(CancellationToken.None);
        Assert.Equal(new[] { "first", "second", "third" }, sent);
        Assert.Equal(0, processor.QueueLength);
        Assert.False(processor.FlushInProgress);
    }

    [Fact]
    public async Task BrokenErrorCallbackAndPersistenceCannotDiscardQueuedSightings()
    {
        var processor = new SightingsQueueProcessor<string>(8, (_, _) => throw new IOException("offline"),
            _ => throw new IOException("disk unavailable"), _ => { }, _ => throw new InvalidOperationException("observer"));
        processor.EnqueueRecovered("a", null);
        processor.EnqueueRecovered("b", null);
        await processor.FlushBatchAsync(CancellationToken.None);
        Assert.Equal(2, processor.QueueLength);
        Assert.Equal(2, processor.GetMetrics().TotalRequeues);
    }

    [Theory]
    [InlineData(.2f, .3, false)]
    [InlineData(2f, .6, true)]
    public void DangerCacheUsesConfiguredLifetime(float lifetime, double elapsed, bool expected)
    {
        var now = new DateTime(2026, 11, 26, 0, 0, 0, DateTimeKind.Utc);
        var cache = new SafeZoneCache(2, lifetime, () => now);
        cache.CacheDangerValue(Vector3.One, 17);
        now = now.AddSeconds(elapsed);
        Assert.Equal(expected ? 1 : 0, cache.GetStatistics().ValidEntries);
        Assert.Equal(expected, cache.TryGetDangerValue(Vector3.One, out var value));
        if (expected) Assert.Equal(17, value);
    }

    [Fact]
    public void DangerCacheExpiresWithoutPlayerMovementAndBoundsItsSize()
    {
        var now = DateTime.UtcNow;
        var cache = new SafeZoneCache(2, 1, () => now);
        for (var i = 0; i < 3000; i++) cache.CacheDangerValue(new Vector3(i * 2, 0, 0), i);
        Assert.InRange(cache.GetStatistics().TotalEntries, 1, 2048);
        now = now.AddSeconds(2);
        cache.Update(Vector3.Zero);
        Assert.Equal(0, cache.GetStatistics().TotalEntries);
    }

    [Fact]
    public void ToastBacklogIsBoundedEvenWhenNoWindowDrainsIt()
    {
        using var diagnostics = new RuntimeDiagnostics();
        for (var i = 0; i < 1000; i++) diagnostics.ReportError("test", "failure " + i);
        var count = 0;
        while (diagnostics.TryDequeueToast(out _)) count++;
        Assert.Equal(200, count);
        Assert.Equal(200, diagnostics.GetSummary().TotalCount);
    }

    [Fact]
    public void LearningStoreNormalizesExplicitNullCollectionsAndElements()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ifate-audit-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "combat_learning.json"),
                "[null,{\"FateKey\":\"test\",\"History\":null,\"MobProfiles\":null},{\"FateKey\":\"other\",\"History\":[null],\"MobProfiles\":[null]}]");
            var store = new CombatLearningStore(directory);
            Assert.Equal(2, store.Count);
            Assert.All(store.GetMutableRecords(), record => { Assert.Empty(record.History); Assert.Empty(record.MobProfiles); });
            store.Save();
            Assert.Equal(2, new CombatLearningStore(directory).Count);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void CommandFunctionRejectionIsNotReportedAsSuccess()
        => Assert.False(IpcSubscriberHelper.TryInvokeActionObject(new RejectedCommand()));

    [Fact]
    public void AvailabilityPropertyFailureIsContained()
        => Assert.False(IpcSubscriberHelper.IsInvocable(new BrokenAvailability()));

    [Fact]
    public void MovementRejectionDoesNotExecuteTheCommandTwice()
    {
        var command = new RejectedMove();
        var movement = new MovementIpc(new Provider(command), null);
        Assert.False(movement.MoveTo([Vector3.One], false));
        Assert.Equal(1, command.Calls);
    }

    [Fact]
    public void FailedPrimaryStopTriesTheNextStopEndpoint()
    {
        var provider = new StopProvider();
        Assert.True(new MovementIpc(provider, null).StopPath());
        Assert.True(provider.Fallback.Called);
    }

    public sealed class RejectedCommand { public bool HasFunction => true; public bool InvokeFunc() => false; }
    public sealed class BrokenAvailability { public bool HasFunction => throw new InvalidOperationException(); }
    public sealed class RejectedMove
    {
        public int Calls;
        public bool HasFunction => true;
        public bool InvokeFunc(List<Vector3> points, bool flying) { Calls++; return false; }
    }
    private sealed class Provider(object command) : IIpcProvider
    {
        public object? GetSubscriber(string label, params Type[] types) => label == "vnavmesh.Path.MoveTo" ? command : null;
    }
    public sealed class StopCommand(bool fail)
    {
        public bool Called;
        public bool HasAction => true;
        public void InvokeAction() { if (fail) throw new IOException(); Called = true; }
    }
    private sealed class StopProvider : IIpcProvider
    {
        private readonly StopCommand primary = new(true);
        public StopCommand Fallback { get; } = new(false);
        public object? GetSubscriber(string label, params Type[] types) => label == "vnavmesh.Path.Stop" ? primary : Fallback;
    }
}
