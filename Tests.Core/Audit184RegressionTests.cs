using System.Numerics;
using iFate.Services;
using Xunit;

public sealed class Audit184RegressionTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 16, 0, 0, DateTimeKind.Utc);

    [Fact] public void NpcPathEndingOutsideRangeGetsAlternativeAndExhaustsFiniteBudget()
    {
        var recovery = new NpcApproachRecovery();
        Assert.False(recovery.Observe(17, Vector3.Zero, Now));
        for (var i = 1; i <= 3; ++i)
        {
            Assert.True(recovery.Observe(17, Vector3.Zero, Now.AddSeconds(5 * i)));
            recovery.Reject(Vector3.One, Now.AddSeconds(5 * i));
        }
        Assert.True(recovery.Exhausted);
        Assert.False(recovery.Allows(Vector3.One));
        Assert.True(recovery.Allows(new Vector3(3, 1, 1)));
        Assert.False(recovery.Observe(18, Vector3.Zero, Now.AddSeconds(20)));
        Assert.False(recovery.Exhausted);
    }
    [Fact] public void NpcMovingInCirclesStillHasSixtySecondApproachLimit()
    {
        var recovery = new NpcApproachRecovery();
        for (var i = 0; i < 60; ++i) Assert.False(recovery.Observe(17, new Vector3(i % 2, 0, 0), Now.AddSeconds(i)));
        Assert.True(recovery.Observe(17, Vector3.Zero, Now.AddSeconds(60)));
    }
    [Fact] public void KnownForeignNpcCannotUseZeroIdFallbackEvenIfVerifiedOrClose()
    {
        Assert.False(NpcFateIdentityPolicy.Allows(8, 7, true));
        Assert.False(NpcFateIdentityPolicy.Allows(0, 7, false));
        Assert.True(NpcFateIdentityPolicy.Allows(0, 7, true));
        Assert.True(NpcFateIdentityPolicy.Allows(7, 7, false));
    }
    [Fact] public void EnabledButStalledCombatSurvivesTargetSwitchesAndRecoversAfterThirtySeconds()
    {
        var watch = new CombatProgressWatchdog();
        Assert.False(watch.Observe(Now, 10, [(1, 100)], false));
        Assert.False(watch.Observe(Now.AddSeconds(20), 10, [(2, 100)], false));
        Assert.True(watch.Observe(Now.AddSeconds(30), 10, [(3, 100)], false));
    }
    [Fact] public void DamageAndFateProgressResetStallWhileDialogueGatheringAndSyncWaitsDoNotAccumulateIt()
    {
        var watch = new CombatProgressWatchdog();
        Assert.False(watch.Observe(Now, 10, [(1, 100)], false));
        Assert.False(watch.Observe(Now.AddSeconds(29), 10, [(1, 99)], false));
        Assert.False(watch.Observe(Now.AddSeconds(31), 10, [(1, 99)], false));
        Assert.False(watch.Observe(Now.AddSeconds(50), 11, [(1, 99)], false));
        Assert.False(watch.Observe(Now.AddSeconds(100), 11, [(1, 99)], true));
        Assert.False(watch.Observe(Now.AddSeconds(150), 11, [(1, 99)], false));
        Assert.True(watch.Observe(Now.AddSeconds(180), 11, [(1, 99)], false));
    }
    [Fact] public void RankReplyDeadlinesIgnoreAcknowledgedAndSupersededRequests()
    {
        var request = new ReplyRequestBudget();
        var first = request.Sent();
        request.Complete();
        Assert.False(request.Timeout(first));
        var second = request.Sent();
        Assert.True(request.Timeout(second));
        Assert.False(request.Timeout(second));
        var third = request.Sent();
        Assert.False(request.Timeout(third));
        Assert.True(request.TimedOut);
    }
    [Fact] public void ExecutedActionsPreventFalseStallsDuringZeroDamageAndSequenceWrapIsProgress()
    {
        var watch = new CombatProgressWatchdog();
        Assert.False(watch.Observe(Now, 10, [(1, 100)], false, ushort.MaxValue));
        Assert.False(watch.Observe(Now.AddSeconds(29), 10, [(1, 100)], false, 0));
        Assert.False(watch.Observe(Now.AddSeconds(31), 10, [(1, 100)], false, 0));
        Assert.True(watch.Observe(Now.AddSeconds(59), 10, [(1, 100)], false, 0));
    }
    [Fact] public void RejectedStrategyIsRetriedWithoutChangingDesiredKeyAndHasFiniteBudget()
    {
        var writes = new StrategyApplicationState();
        Assert.True(writes.ShouldAttempt("forlorn", Now));
        writes.Complete(false, Now);
        Assert.False(writes.ShouldAttempt("forlorn", Now.AddSeconds(1)));
        Assert.True(writes.ShouldAttempt("forlorn", Now.AddSeconds(2)));
        writes.Complete(false, Now.AddSeconds(2));
        Assert.True(writes.ShouldAttempt("forlorn", Now.AddSeconds(7)));
        writes.Complete(false, Now.AddSeconds(7));
        Assert.True(writes.Exhausted);
        Assert.False(writes.ShouldAttempt("forlorn", Now.AddHours(1)));
        Assert.True(writes.ShouldAttempt("new-preset", Now.AddHours(1)));
        writes.Complete(true, Now.AddHours(1));
        Assert.False(writes.ShouldAttempt("new-preset", Now.AddHours(2)));
    }
    [Fact] public void PrivatePresetProvidesPassiveTargetHelperWithoutChangingUserPreset()
    {
        const string saved = """{"Name":"User","Modules":{}}""";
        var clone = System.Text.Json.Nodes.JsonNode.Parse(IFateBossModPreset.Clone(saved, "Private"))!;
        Assert.True(IFateBossModPreset.Contains(clone.ToJsonString(), IFateBossModPreset.AutoTarget));
        Assert.Equal("Passive", clone["Modules"]![IFateBossModPreset.AutoTarget]![0]!["Option"]!.GetValue<string>());
        Assert.Equal("Never", clone["Modules"]![IFateBossModPreset.AutoTarget]![1]!["Option"]!.GetValue<string>());
        Assert.False(IFateBossModPreset.Contains(saved, IFateBossModPreset.AutoTarget));
    }
    [Fact] public void FailedGoldConsumerRetainsReceiptAcrossReloadAndCommittedReceiptDeduplicates()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ifate-receipt-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "receipts.json");
            var reward = new NativeFateReward(17, 817, 0, true, "FATE", Now, 7);
            var inbox = NativeRewardInbox.Open(path);
            Assert.True(inbox.Enqueue(reward));
            Assert.Throws<IOException>(() => inbox.DeliverOne(7, _ => throw new IOException("consumer failed")));
            var restored = NativeRewardInbox.Open(path);
            Assert.True(restored.HasPending(7));
            Assert.False(restored.DeliverOne(8, _ => throw new Exception("wrong character")));
            var count = 0;
            Assert.True(restored.DeliverOne(7, _ => ++count));
            Assert.Equal(1, count);
            Assert.False(NativeRewardInbox.Open(path).Enqueue(reward with { ReceivedUtc = Now.AddSeconds(1) }));
            Assert.True(restored.Enqueue(reward with { ReceivedUtc = Now.AddMinutes(3) }));
        }
        finally { Directory.Delete(directory, true); }
    }
    [Fact] public void GoldCommitWriteFailureRedeliversWithoutDuplicatingSessionCredit()
    {
        var state = new NativeRewardInboxState();
        var failCommit = false;
        var inbox = new NativeRewardInbox(state, s => { if (failCommit && s.Committed.Count > 0) throw new IOException("disk"); });
        var reward = new NativeFateReward(17, 817, 0, true, "FATE", Now, 7);
        inbox.Enqueue(reward);
        var run = new FarmingRun(Now.AddMinutes(-1), 7, 83);
        void Apply(NativeFateReward r) => run.RecordCompletion("817:fate:17", r.ReceivedUtc, r.Zone);
        failCommit = true;
        Assert.Throws<IOException>(() => inbox.DeliverOne(7, Apply));
        Assert.True(inbox.HasPending(7));
        failCommit = false;
        Assert.True(inbox.DeliverOne(7, Apply));
        Assert.Equal(1, run.CompletedFates);
    }
    [Fact] public void GoldFailureBudgetRetainsEvidenceForReviewInsteadOfRetryingForever()
    {
        var state = new NativeRewardInboxState();
        var inbox = new NativeRewardInbox(state, _ => { });
        inbox.Enqueue(new(17, 817, 0, true, "FATE", Now, 7));
        for (var i = 0; i < 3; ++i) Assert.Throws<IOException>(() => inbox.DeliverOne(7, _ => throw new IOException()));
        Assert.Equal(1, inbox.ReviewCount);
        Assert.False(inbox.HasPending(7));
        Assert.Single(state.Pending);
        inbox.RetryReviewed(7);
        Assert.True(inbox.HasPending(7));
        Assert.True(inbox.DeliverOne(7, _ => { }));
        Assert.Empty(state.Pending);
    }
    [Fact] public void ClosedLogsRespectAgeAndCountBudgetsWithoutDeletingActiveOrUnrelatedFiles()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ifate-retention-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            var active = Path.Combine(directory, "ifate-errors-active.jsonl");
            File.WriteAllText(active, "active");
            File.WriteAllText(Path.Combine(directory, "other.jsonl"), "keep");
            for (var i = 0; i < 5; ++i)
            {
                var path = Path.Combine(directory, $"ifate-errors-{i}.jsonl");
                File.WriteAllText(path, "closed"); File.SetLastWriteTimeUtc(path, Now.AddDays(-i));
            }
            ErrorLogRetention.Prune(directory, active, Now, maximumFiles: 3, maximumDays: 2);
            Assert.Equal(3, Directory.GetFiles(directory, "ifate-errors-*.jsonl").Length);
            Assert.True(File.Exists(active)); Assert.True(File.Exists(Path.Combine(directory, "other.jsonl")));
            ErrorLogRetention.Prune(directory, active, Now, maximumBytes: 32L * 1024 * 1024);
            Assert.Single(Directory.GetFiles(directory, "ifate-errors-*.jsonl"));
        }
        finally { Directory.Delete(directory, true); }
    }
    [Fact] public void CompanionProgressDistinguishesRankCapMaximumAndUnavailableData()
    {
        var normal = HudProgressFormatting.Companion(1, 0, 2000, 4000, true);
        Assert.Equal(.5f, normal.Fraction); Assert.Contains("Rank 1/20", normal.Label);
        var cap = HudProgressFormatting.Companion(10, 0, 0, 1458000, true);
        Assert.Null(cap.Fraction); Assert.Contains("onion", cap.Details);
        Assert.Equal(1f, HudProgressFormatting.Companion(20, 10, 0, 0, true).Fraction);
        Assert.Null(HudProgressFormatting.Companion(0, 0, 0, 0, false).Fraction);
        Assert.Contains("cap 11", HudProgressFormatting.Companion(10, 1, 1000, 1458000, true).Details);
    }
}
