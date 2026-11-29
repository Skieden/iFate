using Dalamud.Plugin.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const double AntiAfkCommandIntervalSeconds = 60d;

    private DateTime lastAntiAfkCommandUtc = DateTime.MinValue;
    private DateTime lastAntiAfkFailureUtc = DateTime.MinValue;

    private void OnFrameworkUpdate(IFramework framework)
    {
        if (!this.teleportHandoff.IsPending)
        {
            this.RunRuntimeUiPhase(null, "CombatTimeline", this.TickCombatTimeline);
            this.RunRuntimeUiPhase(null, "OccultAssistance", this.TickOccultAssistance);
        }
        this.TickRuntimeForFrameworkUpdate();

        if (!this.ShouldIssueAntiAfkKeepAlive())
        {
            return;
        }

        var now = DateTime.UtcNow;
        if ((now - this.lastAntiAfkCommandUtc).TotalSeconds < AntiAfkCommandIntervalSeconds)
        {
            return;
        }

        this.lastAntiAfkCommandUtc = now;
        if (!ClientInterop.ResetAfkTimers())
        {
            if ((now - this.lastAntiAfkFailureUtc).TotalSeconds >= AntiAfkCommandIntervalSeconds)
            {
                this.pluginLog?.Warning("Could not reset the client idle timers while iFate automation was armed.");
                this.lastAntiAfkFailureUtc = now;
            }

            return;
        }

        this.lastAntiAfkCommandUtc = now;
        this.lastAntiAfkFailureUtc = DateTime.MinValue;
    }

    private bool ShouldIssueAntiAfkKeepAlive()
    {
        if (!this.configuration.PreventAfkWhileAutomating
            || !this.clientState.IsLoggedIn
            || !this.playerState.IsLoaded
            || this.framework.IsFrameworkUnloading)
        {
            return false;
        }

        return this.HasAnyActiveAutomationSession();
    }
}
