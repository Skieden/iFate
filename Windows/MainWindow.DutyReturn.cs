using Dalamud.Game.ClientState.Conditions;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private readonly DutyReturnTicket dutyReturnTicket = new();
    private long dutyReturnGeneration;
    private FarmingRun? dutyReturnRun;
    private bool dutyReturnEntered;
    private long dutyReturnScheduled;

    private void CancelDutyReturn()
    {
        this.dutyReturnTicket.Cancel(); this.dutyReturnRun = null;
        this.dutyReturnEntered = false; this.dutyReturnScheduled = 0;
    }

    private void PauseForDuty(bool entered)
    {
        if (this.farmingRun is not { IsPaused: false } run) return;
        this.PauseFarmingRun();
        if (!this.configuration.FarmingRun.AutoResumeAfterDuty) return;
        this.dutyReturnRun = run; this.dutyReturnEntered = entered;
        this.dutyReturnGeneration = this.dutyReturnTicket.Arm(run.CharacterId);
        this.farmingRunStatus = "Paused for duty; automatic return is armed. Manual pause or stop cancels it.";
    }

    private void OnFarmingConditionChanged(ConditionFlag flag, bool value)
    {
        if (this.disposed) return;
        try
        {
            if (flag == ConditionFlag.BoundByDuty && value)
            {
                if (this.dutyReturnRun is not null) this.dutyReturnEntered = true;
                else this.PauseForDuty(true);
                return;
            }
            if (value || flag is not (ConditionFlag.BoundByDuty or ConditionFlag.BetweenAreas or ConditionFlag.BetweenAreas51)) return;
            if (!this.dutyReturnEntered || this.dutyReturnRun is null || this.condition[ConditionFlag.BoundByDuty]
                || this.condition[ConditionFlag.BetweenAreas] || this.condition[ConditionFlag.BetweenAreas51]) return;
            var ticket = this.dutyReturnGeneration;
            if (this.dutyReturnScheduled == ticket) return;
            this.dutyReturnScheduled = ticket;
            _ = this.ResumeAfterDutyAsync(ticket, this.dutyReturnRun);
        }
        catch (Exception ex) { this.CancelDutyReturn(); this.pluginLog.Warning(ex, "Duty return condition handling failed; remaining paused."); }
    }

    private async Task ResumeAfterDutyAsync(long ticket, FarmingRun run)
    {
        try
        {
            await this.framework.RunOnTick(() =>
            {
                if (this.disposed || !this.dutyReturnTicket.Matches(ticket, this.playerState.ContentId)
                    || !ReferenceEquals(run, this.farmingRun)) return;
                this.dutyReturnScheduled = 0;
                if (this.condition[ConditionFlag.BoundByDuty] || this.condition[ConditionFlag.BetweenAreas]
                    || this.condition[ConditionFlag.BetweenAreas51]) return;
                this.CancelDutyReturn();
                if (!this.configuration.FarmingRun.AutoResumeAfterDuty || !this.clientState.IsLoggedIn
                    || this.objectTable.LocalPlayer is not { IsDead: false } || this.HasAnyActiveAutomationSession()
                    || this.condition[ConditionFlag.InCombat] || this.IsAutomationSafetyLockoutActive()) return;
                this.ResumeFarmingRun();
                this.farmingRunStatus = run.IsPaused ? "Duty ended; a safety guard requires manual resume." : "Duty ended; farming resumed.";
            }, TimeSpan.FromSeconds(5), cancellationToken: this.backgroundLifetime.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { this.pluginLog.Warning(ex, "Duty return failed; remaining paused."); }
    }
}
