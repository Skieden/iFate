using System;
using System.Threading;
using System.Numerics;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace iFate.Services
{
    public enum LeveRunResult
    {
        Started,
        Completed,
        Failed,
        Cancelled,
        NotAvailable,
    }

    public sealed class LeveRunner
    {
        private readonly IQuestionableIpc questionable;
        private readonly INavMovementIpc movement;
        private readonly ActivityJournal? activityJournal;
        private readonly TimeSpan movementStuckThreshold;
        private readonly TimeSpan movementRecoveryCooldown;
        private readonly int maxMovementRecoveryAttempts;

        public LeveRunner(IQuestionableIpc questionable, INavMovementIpc movement, ActivityJournal? activityJournal = null,
            TimeSpan? movementStuckThreshold = null, TimeSpan? movementRecoveryCooldown = null, int? maxMovementRecoveryAttempts = null)
        {
            this.questionable = questionable;
            this.movement = movement;
            this.activityJournal = activityJournal;
            this.movementStuckThreshold = movementStuckThreshold ?? TimeSpan.FromSeconds(20);
            this.movementRecoveryCooldown = movementRecoveryCooldown ?? TimeSpan.FromSeconds(3);
            this.maxMovementRecoveryAttempts = maxMovementRecoveryAttempts ?? 3;
        }

        public async Task<LeveRunResult> RunLeveAsync(int questId, bool dryRun, TimeSpan timeout, CancellationToken ct)
        {
            if (dryRun)
            {
                // Non-destructive detect-only flow: check available IPCs
                var any = this.questionable.AnyIpcAvailable();
                return any ? LeveRunResult.Started : LeveRunResult.NotAvailable;
            }

            if (ct.IsCancellationRequested) return LeveRunResult.Cancelled;

            // Prefer an explicit AcceptQuest if available, otherwise fall back to StartQuest
            IpcResult<bool> startRes;
            try
            {
                startRes = this.questionable.AcceptQuest(questId);
                if (!startRes.Success)
                {
                    startRes = this.questionable.StartQuest(questId);
                }
            }
            catch
            {
                startRes = this.questionable.StartQuest(questId);
            }

            if (!startRes.Success)
            {
                return LeveRunResult.Failed;
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            // Wait for acceptance
            while (sw.Elapsed < timeout)
            {
                if (ct.IsCancellationRequested) return LeveRunResult.Cancelled;
                var accepted = this.questionable.IsQuestAccepted(questId);
                if (accepted.Success && accepted.Value)
                {
                    break;
                }

                // If the automation reports it's not running, treat as completed and stop waiting
                try
                {
                    var runningCheck = this.questionable.IsRunning();
                    if (runningCheck.Success && !runningCheck.Value)
                    {
                        break;
                    }
                }
                catch { }

                await Task.Delay(250, ct).ContinueWith(_ => { });
            }

            if (sw.Elapsed >= timeout) return LeveRunResult.Failed;

            // Monitor running state with movement watchdog/recovery
            DateTime? movementStartedAt = null;
            var movementRecoveryAttempts = 0;

            while (true)
            {
                if (ct.IsCancellationRequested) return LeveRunResult.Cancelled;
                var running = this.questionable.IsRunning();
                if (!running.Success)
                {
                    // If unavailable, assume completed after a short wait
                    await Task.Delay(500, ct).ContinueWith(_ => { });
                    return LeveRunResult.Completed;
                }

                if (!running.Value)
                {
                    // Attempt to hand in the quest when not running anymore
                    try
                    {
                        var hand = this.questionable.HandInQuest(questId);
                        if (hand.Success)
                        {
                            // success recorded in activity journal
                            this.activityJournal?.Record(ActivityJournalOrigin.Automated, "Questionable", "HandIn", hand.Value ? "Success" : "Failed", questId.ToString(), $"Quest {questId}");
                        }
                    }
                    catch { }

                    return LeveRunResult.Completed;
                }

                // Movement watchdog: detect stuck pathfinds and attempt recovery
                bool pathRunning = false;
                try
                {
                    pathRunning = this.movement.IsPathRunning() || this.movement.IsSimpleMovePathfindInProgress();
                }
                catch
                {
                    pathRunning = false;
                }

                if (pathRunning)
                {
                    if (movementStartedAt is null)
                    {
                        movementStartedAt = DateTime.UtcNow;
                    }
                    else if (DateTime.UtcNow - movementStartedAt > this.movementStuckThreshold)
                    {
                        movementRecoveryAttempts++;
                        this.activityJournal?.Record(ActivityJournalOrigin.Automated, "Questionable", "MovementRecoveryAttempt", $"Attempt {movementRecoveryAttempts}/{this.maxMovementRecoveryAttempts}", questId.ToString(), $"Quest {questId}");
                        if (movementRecoveryAttempts > this.maxMovementRecoveryAttempts)
                        {
                            this.activityJournal?.Record(ActivityJournalOrigin.Automated, "Questionable", "MovementRecoveryFailed", $"Exceeded {this.maxMovementRecoveryAttempts} recovery attempts", questId.ToString(), $"Quest {questId}");
                            return LeveRunResult.Failed;
                        }

                        try
                        {
                            // Cancel current pathfinds and stop movement
                            try { this.movement.CancelAllPathfinds(); } catch { }
                            try { this.movement.StopPath(); } catch { }

                            // If there are waypoints, try re-issuing movement to the last waypoint
                            try
                            {
                                var wps = this.movement.ListWaypoints();
                                if (wps is not null && wps.Count > 0)
                                {
                                    var dest = wps[wps.Count - 1];
                                    try { this.movement.PathfindAndMoveTo(dest, false); } catch { }
                                }
                            }
                            catch { }
                        }
                        catch { }

                        movementStartedAt = null;
                        this.activityJournal?.Record(ActivityJournalOrigin.Automated, "Questionable", "MovementRecoveryIssued", $"Attempt {movementRecoveryAttempts}/{this.maxMovementRecoveryAttempts}", questId.ToString(), $"Quest {questId}");
                        await Task.Delay(this.movementRecoveryCooldown, ct).ContinueWith(_ => { });
                        try
                        {
                            var stillRunning = this.movement.IsPathRunning() || this.movement.IsSimpleMovePathfindInProgress();
                            if (!stillRunning)
                            {
                                this.activityJournal?.Record(ActivityJournalOrigin.Automated, "Questionable", "MovementRecoverySucceeded", $"Attempt {movementRecoveryAttempts}", questId.ToString(), $"Quest {questId}");
                            }
                        }
                        catch { }
                    }
                }
                else
                {
                    movementStartedAt = null;
                }

                await Task.Delay(500, ct).ContinueWith(_ => { });
            }
        }

        public async Task<LeveRunResult> RunBookAutoAsync(iFate.Content.AnimusBookDefinition book, bool dryRun, TimeSpan perQuestTimeout, CancellationToken ct)
        {
            if (book is null) return LeveRunResult.NotAvailable;

            if (dryRun)
            {
                // non-destructive detect-only: probe and return
                return this.questionable.AnyIpcAvailable() ? LeveRunResult.Started : LeveRunResult.NotAvailable;
            }

            try
            {
                // Dispatch commands via existing best-effort RunFullAutoForBook
                var dispatched = false;
                try
                {
                    dispatched = this.questionable.RunFullAutoForBook(book);
                }
                catch
                {
                    // best-effort
                    dispatched = false;
                }

                if (!dispatched)
                {
                    return LeveRunResult.Failed;
                }

                // wait until not running or timeout, with movement watchdog to recover stuck navigation
                var overall = System.Diagnostics.Stopwatch.StartNew();
                DateTime? movementStartedAt = null;
                var movementRecoveryAttempts = 0;

                while (!ct.IsCancellationRequested && overall.Elapsed < TimeSpan.FromMinutes(5))
                {
                    var running = this.questionable.IsRunning();
                    if (!running.Success) return LeveRunResult.Completed;
                    if (!running.Value) return LeveRunResult.Completed;

                    bool pathRunning = false;
                    try
                    {
                        pathRunning = this.movement.IsPathRunning() || this.movement.IsSimpleMovePathfindInProgress();
                    }
                    catch
                    {
                        pathRunning = false;
                    }

                    if (pathRunning)
                    {
                        if (movementStartedAt is null)
                        {
                            movementStartedAt = DateTime.UtcNow;
                        }
                        else if (DateTime.UtcNow - movementStartedAt > this.movementStuckThreshold)
                        {
                            movementRecoveryAttempts++;
                            this.activityJournal?.Record(ActivityJournalOrigin.Automated, "Questionable", "MovementRecoveryAttempt", $"Attempt {movementRecoveryAttempts}/{this.maxMovementRecoveryAttempts}", book.BookKey, book.Title);
                            if (movementRecoveryAttempts > this.maxMovementRecoveryAttempts)
                            {
                                this.activityJournal?.Record(ActivityJournalOrigin.Automated, "Questionable", "MovementRecoveryFailed", $"Exceeded {this.maxMovementRecoveryAttempts} recovery attempts", book.BookKey, book.Title);
                                return LeveRunResult.Failed;
                            }

                            try { this.movement.CancelAllPathfinds(); } catch { }
                            try { this.movement.StopPath(); } catch { }
                            try
                            {
                                var wps = this.movement.ListWaypoints();
                                if (wps is not null && wps.Count > 0)
                                {
                                    var dest = wps[wps.Count - 1];
                                    try { this.movement.PathfindAndMoveTo(dest, false); } catch { }
                                }
                            }
                            catch { }

                            // If we reissued movement, record success when it clears (book context)
                            movementStartedAt = null;
                            this.activityJournal?.Record(ActivityJournalOrigin.Automated, "Questionable", "MovementRecoveryIssued", $"Attempt {movementRecoveryAttempts}/{this.maxMovementRecoveryAttempts}", book.BookKey, book.Title);
                            // Wait shortly to see if movement resumes then clears
                            await Task.Delay(this.movementRecoveryCooldown, ct).ContinueWith(_ => { });
                            try
                            {
                                var stillRunning = this.movement.IsPathRunning() || this.movement.IsSimpleMovePathfindInProgress();
                                if (!stillRunning)
                                {
                                    this.activityJournal?.Record(ActivityJournalOrigin.Automated, "Questionable", "MovementRecoverySucceeded", $"Attempt {movementRecoveryAttempts}", book.BookKey, book.Title);
                                }
                            }
                            catch { }
                        }
                    }
                    else
                    {
                        movementStartedAt = null;
                    }

                    await Task.Delay(1000, ct).ContinueWith(_ => { });
                }

                return ct.IsCancellationRequested ? LeveRunResult.Cancelled : LeveRunResult.Failed;
            }
            catch (OperationCanceledException)
            {
                return LeveRunResult.Cancelled;
            }
        }
    }
}
