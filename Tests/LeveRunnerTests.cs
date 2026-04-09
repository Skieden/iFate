using System;
using System.Threading;
using System.Threading.Tasks;
using iFate.Services;
using Xunit;

namespace iFate.Tests
{
    public class LeveRunnerTests
    {
        private sealed class FakeQuestionable : IQuestionableIpc
        {
            public bool AnyAvailable { get; set; }
            public bool StartSucceeds { get; set; }
            public bool Accepted { get; set; }
            public bool Running { get; set; }
            public bool AcceptSucceeds { get; set; }
            public bool HandInSucceeds { get; set; }
            public bool AcceptCalled { get; private set; }
            public bool HandInCalled { get; private set; }

            public bool AnyIpcAvailable() => this.AnyAvailable;
            public System.Collections.Generic.IEnumerable<string> ProbeAvailableIpcs() => Array.Empty<string>();
            public System.Collections.Generic.IEnumerable<QuestionableIpcInfo> ProbeAvailableIpcsDetailed() => Array.Empty<QuestionableIpcInfo>();
            public bool RunFullAutoForBook(iFate.Content.AnimusBookDefinition book) => false;
            public IpcResult<bool> IsQuestAccepted(int questId) => IpcResult<bool>.FromSuccess(this.Accepted);
            public IpcResult<bool> IsQuestComplete(int questId) => IpcResult<bool>.FromSuccess(false);
            public IpcResult<bool> StartQuest(int questId) => this.StartSucceeds ? IpcResult<bool>.FromSuccess(true) : IpcResult<bool>.FromFailure("fail");
            public IpcResult<bool> AcceptQuest(int questId) { this.AcceptCalled = true; return this.AcceptSucceeds ? IpcResult<bool>.FromSuccess(true) : IpcResult<bool>.FromFailure("fail"); }
            public IpcResult<bool> HandInQuest(int questId) { this.HandInCalled = true; return this.HandInSucceeds ? IpcResult<bool>.FromSuccess(true) : IpcResult<bool>.FromFailure("not accepted"); }
            public IpcResult<int?> GetCurrentQuestId() => IpcResult<int?>.FromSuccess(null);
            public IpcResult<object?> GetCurrentStepData(int questId) => IpcResult<object?>.FromSuccess(null);
            public IpcResult<bool> IsRunning() => IpcResult<bool>.FromSuccess(this.Running);
            public IpcResult<bool> Stop() => IpcResult<bool>.FromSuccess(true);
            public IpcResult<bool> StartGathering(int gatherId) => IpcResult<bool>.FromFailure("na");
            public IpcResult<bool> AddQuestPriority(int questId) => IpcResult<bool>.FromFailure("na");
            public string DumpProbeResultsToFile(string? fileName = null) => string.Empty;
        }

        private sealed class FakeNavMovement : INavMovementIpc
        {
            private bool pathRunning = false;
            private readonly List<System.Numerics.Vector3> waypoints = new();
            private readonly bool succeedOnRetry;

            public FakeNavMovement(bool initialPathRunning = false, bool succeedOnRetry = true)
            {
                this.pathRunning = initialPathRunning;
                this.succeedOnRetry = succeedOnRetry;
            }

            public bool IsPathRunning() => this.pathRunning;
            public bool IsSimpleMovePathfindInProgress() => this.pathRunning;
            public bool CancelAllPathfinds() { this.pathRunning = false; return true; }
            public bool StopPath() { this.pathRunning = false; return true; }
            public System.Collections.Generic.List<System.Numerics.Vector3> ListWaypoints() => this.waypoints;
            public System.Threading.Tasks.Task<System.Collections.Generic.List<System.Numerics.Vector3>>? PathfindCancelable(System.Numerics.Vector3 start, System.Numerics.Vector3 end, bool flying, System.Threading.CancellationToken cancellationToken) => null;
            public bool PathfindAndMoveTo(System.Numerics.Vector3 destination, bool flying)
            {
                if (this.succeedOnRetry)
                {
                    // simulate movement started then completed
                    this.pathRunning = true;
                    Task.Delay(50).ContinueWith(_ => this.pathRunning = false);
                    return true;
                }

                return false;
            }
        }

        [Fact]
        public async Task MovementRecoveryRetriesAndSucceeds()
        {
            var fake = new FakeQuestionable { AnyAvailable = true, StartSucceeds = true, Accepted = true, Running = true };
            // Simulate the external automation finishing shortly after recovery attempts begin
            _ = Task.Run(async () => { await Task.Delay(300); fake.Running = false; });
            // initial path is stuck; PathfindAndMoveTo will clear pathRunning shortly
            var nav = new FakeNavMovement(initialPathRunning: true, succeedOnRetry: true);
            var runner = new LeveRunner(fake, nav, null, movementStuckThreshold: TimeSpan.FromMilliseconds(100), movementRecoveryCooldown: TimeSpan.FromMilliseconds(50), maxMovementRecoveryAttempts: 2);
            var res = await runner.RunLeveAsync(123, dryRun: false, TimeSpan.FromSeconds(1), CancellationToken.None);
            Assert.NotEqual(LeveRunResult.Failed, res);
        }

        [Fact]
        public async Task DryRunReturnsStartedWhenAnyAvailable()
        {
            var fake = new FakeQuestionable { AnyAvailable = true };
            var runner = new LeveRunner(fake, new FakeNavMovement(), null);
            var res = await runner.RunLeveAsync(123, dryRun: true, TimeSpan.FromSeconds(1), CancellationToken.None);
            Assert.Equal(LeveRunResult.Started, res);
        }

        [Fact]
        public async Task StartQuestFailsWhenStartFails()
        {
            var fake = new FakeQuestionable { AnyAvailable = true, StartSucceeds = false };
            var runner = new LeveRunner(fake, new FakeNavMovement(), null);
            var res = await runner.RunLeveAsync(123, dryRun: false, TimeSpan.FromSeconds(1), CancellationToken.None);
            Assert.Equal(LeveRunResult.Failed, res);
        }

        [Fact]
        public async Task CompleteWhenNotRunning()
        {
            var fake = new FakeQuestionable { AnyAvailable = true, StartSucceeds = true, Accepted = true, Running = false };
            var runner = new LeveRunner(fake, new FakeNavMovement(), null);
            var res = await runner.RunLeveAsync(123, dryRun: false, TimeSpan.FromSeconds(2), CancellationToken.None);
            Assert.Equal(LeveRunResult.Completed, res);
        }

        [Fact]
        public async Task RunBookAutoDryRunDetectsAvailability()
        {
            var fake = new FakeQuestionable { AnyAvailable = true, StartSucceeds = true };
            var runner = new LeveRunner(fake, new FakeNavMovement(), null);
            var res = await runner.RunBookAutoAsync(iFate.Content.AnimusBookCatalog.AllBooks().FirstOrDefault()!, dryRun: true, TimeSpan.FromSeconds(1), CancellationToken.None);
            Assert.Equal(LeveRunResult.Started, res);
        }

        [Fact]
        public async Task RunLeveCancelledReturnsCancelled()
        {
            var fake = new FakeQuestionable { AnyAvailable = true, StartSucceeds = true, Accepted = true, Running = true };
            var runner = new LeveRunner(fake, new FakeNavMovement(), null);
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var res = await runner.RunLeveAsync(123, dryRun: false, TimeSpan.FromSeconds(1), cts.Token);
            Assert.Equal(LeveRunResult.Cancelled, res);
        }

        [Fact]
        public async Task AcceptQuestUsedWhenStartFails()
        {
            var fake = new FakeQuestionable { AnyAvailable = true, StartSucceeds = false, AcceptSucceeds = true, Running = false };
            var runner = new LeveRunner(fake, new FakeNavMovement(), null);
            var res = await runner.RunLeveAsync(123, dryRun: false, TimeSpan.FromSeconds(1), CancellationToken.None);
            Assert.Equal(LeveRunResult.Completed, res);
            Assert.True(fake.AcceptCalled);
        }

        [Fact]
        public async Task HandInCalledOnCompletion()
        {
            var fake = new FakeQuestionable { AnyAvailable = true, StartSucceeds = true, Running = false, HandInSucceeds = true };
            var runner = new LeveRunner(fake, new FakeNavMovement(), null);
            var res = await runner.RunLeveAsync(123, dryRun: false, TimeSpan.FromSeconds(1), CancellationToken.None);
            Assert.Equal(LeveRunResult.Completed, res);
            Assert.True(fake.HandInCalled);
        }
    }
}
