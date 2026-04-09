using System.Numerics;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private static readonly TimeSpan ContinuousFateAttemptCooldown = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan ContinuousFateCompletionCooldown = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan ContinuousFateChainGrace = TimeSpan.FromSeconds(6);
    private static readonly Vector4 ContinuousFateArmedColor = new(0.68f, 0.80f, 0.95f, 1f);

    private readonly Dictionary<string, DateTime> continuousFateSkipUntilUtc = new(StringComparer.Ordinal);

    private void TryMaintainContinuousFateAutomation()
    {
        if (!this.configuration.EnableContinuousFateAutomation
            || !this.clientState.IsLoggedIn
            || !this.configuration.UseNavigation
            || this.IsAutomationSafetyLockoutActive())
        {
            return;
        }

        if (this.pendingPostFateMount is not null)
        {
            return;
        }

        if (this.activeRoute is not null
            || this.activeRouteTeleport is not null
            || this.activeArrival is not null
            || this.activeFateInteraction is not null
            || this.activeAnimusEnemyAutomation is not null)
        {
            return;
        }

        if (this.objectTable.LocalPlayer is null || !this.movementIpc.IsVnavmeshReady())
        {
            return;
        }

        var now = DateTime.UtcNow;
        this.PruneContinuousFateCooldowns(now);

        FateViewModel? candidate;
        if (this.pendingFateChainContinuation is { } pending)
        {
            if ((now - pending.CompletedUtc) <= ContinuousFateChainGrace)
            {
                return;
            }

            candidate = this.FindNextContinuousFateCandidate(now, pending.FateKey);
            if (candidate is null)
            {
                return;
            }

            this.pendingFateChainContinuation = null;
            this.pluginLog?.Information(
                "Continuous FATE automation moved on from {FateName} after the chained follow-up grace window and selected {NextFate}.",
                pending.FateName,
                candidate.Name);
        }
        else
        {
            candidate = this.FindNextContinuousFateCandidate(now);
            if (candidate is null)
            {
                const string idleMessage = "Continuous FATE automation is armed; waiting for a detected live FATE that matches the current filters.";
                if (!string.Equals(this.routeActionStatus, idleMessage, StringComparison.Ordinal))
                {
                    this.SetRouteActionStatus(idleMessage, ContinuousFateArmedColor);
                }

                return;
            }
        }

        this.continuousFateSkipUntilUtc[candidate.Key] = now.Add(ContinuousFateAttemptCooldown);
        this.SelectTrackedFate(candidate, ActivityJournalOrigin.Automated, "Continuous farming", "Continuous farming selected a live FATE", copyPin: false);
        this.pluginLog?.Information(
            "Continuous FATE automation selected {FateName}; priority={PriorityScore}, distance={Distance:0.0}, remaining={RemainingSeconds}s, type={FateType}.",
            candidate.Name,
            candidate.PriorityScore,
            candidate.Distance,
            candidate.TimeRemainingSeconds,
            candidate.FateTypeLabel);
        this.StartRouteToFate(candidate, ActivityJournalOrigin.Automated, "Continuous farming armed a route");
        if (!this.IsAutomationTargetArmed(candidate.Key))
        {
            this.pluginLog?.Warning(
                "Continuous FATE automation could not arm {FateName}; it will be retried after a short cooldown.",
                candidate.Name);
        }
    }

    private FateViewModel? FindNextContinuousFateCandidate(DateTime now, string? excludedFateKey = null)
    {
        if (this.configuration.PreferSelectedAnimusBookFates)
        {
            var selectedBookCandidate = this.FindNextLiveSelectedAnimusBookFateCandidate(now, excludedFateKey);
            if (selectedBookCandidate is not null)
            {
                return selectedBookCandidate;
            }
        }

        foreach (var fate in this.visibleFates)
        {
            if (!string.IsNullOrWhiteSpace(excludedFateKey)
                && string.Equals(fate.Key, excludedFateKey, StringComparison.Ordinal))
            {
                continue;
            }

            if (fate.TimeRemainingSeconds <= 0 || fate.ProgressPercent >= 100f)
            {
                continue;
            }

            if (this.continuousFateSkipUntilUtc.TryGetValue(fate.Key, out var skipUntilUtc) && now < skipUntilUtc)
            {
                continue;
            }

            return fate;
        }

        return null;
    }

    private string BuildContinuousFateAutomationDetail()
    {
        var now = DateTime.UtcNow;
        this.PruneContinuousFateCooldowns(now);

        if (this.pendingFateChainContinuation is { } pending)
        {
            if ((now - pending.CompletedUtc) <= ContinuousFateChainGrace)
            {
                return $"Continuous farming is on. Waiting a moment to see whether {pending.FateName} chains into something else.";
            }
        }

        if (this.configuration.PreferSelectedAnimusBookFates)
        {
            var selectedBookCandidate = this.FindNextLiveSelectedAnimusBookFateCandidate(now, this.pendingFateChainContinuation?.FateKey);
            if (selectedBookCandidate is not null)
            {
                return $"Continuous farming is on. {selectedBookCandidate.Name} is next because it matches the explicitly selected Animus book.";
            }

            if (this.GetExplicitlySelectedAnimusBook() is null)
            {
                return this.visibleFates.Count > 0
                    ? "Continuous farming is on. Selected-book preference is enabled, but no Animus book is explicitly selected yet, so standard live FATE ranking is in effect."
                    : "Continuous farming is on. Selected-book preference is enabled; choose an Animus book to prioritize its live FATEs when they appear.";
            }
        }

        var nextCandidate = this.FindNextContinuousFateCandidate(now, this.pendingFateChainContinuation?.FateKey);
        if (nextCandidate is not null)
        {
            return $"Continuous farming is on. {nextCandidate.Name} is next under the current filters.";
        }

        return this.visibleFates.Count > 0
            ? "Continuous farming is on, but the live FATEs around you are cooling down, wrapping up, or reserved for a chain follow-up."
            : "Continuous farming is on. Waiting for a live FATE that matches the current filters.";
    }

    private void DeferContinuousFateAutomation(string? fateKey, string fateName, TimeSpan duration, string reason)
    {
        if (string.IsNullOrWhiteSpace(fateKey))
        {
            return;
        }

        var skipUntilUtc = DateTime.UtcNow.Add(duration);
        if (this.continuousFateSkipUntilUtc.TryGetValue(fateKey, out var existingSkipUntilUtc) && existingSkipUntilUtc >= skipUntilUtc)
        {
            return;
        }

        this.continuousFateSkipUntilUtc[fateKey] = skipUntilUtc;
        this.pluginLog?.Information(
            "Continuous FATE automation deferred {FateName} for {Seconds:0}s ({Reason}).",
            fateName,
            duration.TotalSeconds,
            reason);
    }

    private bool HasContinuousFateAutomationArmed()
        => this.configuration.EnableContinuousFateAutomation
            || this.pendingFateChainContinuation is not null;

    private void SetContinuousFateAutomationEnabled(bool enabled, string area = "Automation settings")
    {
        var previousValue = this.configuration.EnableContinuousFateAutomation;
        if (enabled)
        {
            this.configuration.EnableContinuousFateAutomation = true;
            this.configuration.Save();
            this.pendingFateChainContinuation = null;
            this.continuousFateSkipUntilUtc.Clear();
            this.ClearAutomationSafetyLockout();
            this.RecordSettingChange("Continuous FATE automation", previousValue, true, area);
            this.RecordManualActivity("Continuous farming", "Armed continuous farming", this.BuildContinuousFateAutomationDetail());
            this.SetRouteActionStatus("Continuous FATE automation armed; scanning detected live FATEs that match the current filters.", ContinuousFateArmedColor);
            this.UpdateAutomationStageSnapshot();
            return;
        }

        var hadContinuousFateAutomation = this.DisableContinuousFateAutomation();
        if (previousValue != enabled)
        {
            this.RecordSettingChange("Continuous FATE automation", previousValue, false, area);
        }

        if (previousValue || hadContinuousFateAutomation)
        {
            this.RecordManualActivity("Continuous farming", "Disabled continuous farming", this.activeRoute is null && this.activeArrival is null && this.activeFateInteraction is null && this.activeAnimusEnemyAutomation is null
                ? "Current automation chain cleared."
                : "Current route will finish, but continuous follow-up selection is disabled.");
        }

        if (this.activeRoute is null && this.activeArrival is null && this.activeFateInteraction is null && this.activeAnimusEnemyAutomation is null && this.activeRouteTeleport is null)
        {
            this.SetRouteActionStatus("Continuous FATE automation disabled.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        }

        this.UpdateAutomationStageSnapshot();
    }

    private bool DisableContinuousFateAutomation()
    {
        var hadContinuousFateAutomation = this.HasContinuousFateAutomationArmed()
            || this.continuousFateSkipUntilUtc.Count > 0;
        if (this.configuration.EnableContinuousFateAutomation)
        {
            this.configuration.EnableContinuousFateAutomation = false;
            this.configuration.Save();
        }

        this.pendingFateChainContinuation = null;
        this.continuousFateSkipUntilUtc.Clear();
        return hadContinuousFateAutomation;
    }

    private void StopContinuousFateAutomationFromUi()
    {
        if (!this.DisableContinuousFateAutomation())
        {
            return;
        }

        this.ClearPendingPostFateMount();
        this.RecordManualActivity("Continuous farming", "Turned off continuous farming");
        this.StopMovementInternal(clearRoute: true);
        this.SetRouteActionStatus("Continuous FATE automation disabled.", new Vector4(0.84f, 0.76f, 0.50f, 1f));
        this.UpdateAutomationStageSnapshot();
    }

    private bool IsAutomationTargetArmed(string fateKey)
        => string.Equals(this.activeRoute?.FateKey, fateKey, StringComparison.Ordinal)
            || string.Equals(this.activeArrival?.FateKey, fateKey, StringComparison.Ordinal)
            || string.Equals(this.activeFateInteraction?.FateKey, fateKey, StringComparison.Ordinal);

    private bool HasAnyActiveAutomationSession()
        => this.activeRoute is not null
            || this.activeRouteTeleport is not null
            || this.activeArrival is not null
            || this.activeFateInteraction is not null
            || this.activeAnimusEnemyAutomation is not null
            || this.pendingPostFateMount is not null
            || this.pendingFateChainContinuation is not null;

    private bool HasAnyAutomationSessionArmed()
        => this.HasAnyActiveAutomationSession()
            || this.configuration.EnableContinuousFateAutomation;

    private void PruneContinuousFateCooldowns(DateTime now)
    {
        List<string>? expiredKeys = null;
        foreach (var pair in this.continuousFateSkipUntilUtc)
        {
            if (pair.Value > now)
            {
                continue;
            }

            expiredKeys ??= [];
            expiredKeys.Add(pair.Key);
        }

        if (expiredKeys is null)
        {
            return;
        }

        foreach (var expiredKey in expiredKeys)
        {
            this.continuousFateSkipUntilUtc.Remove(expiredKey);
        }
    }
}