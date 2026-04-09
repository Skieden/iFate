using Dalamud.Plugin.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const double AntiAfkCommandIntervalSeconds = 240d;
    private static readonly string AntiAfkKeepAliveCommand = "/status off";

    private DateTime lastAntiAfkCommandUtc = DateTime.MinValue;
    private DateTime lastAntiAfkFailureUtc = DateTime.MinValue;

    private void OnFrameworkUpdate(IFramework framework)
    {
        if (!this.ShouldIssueAntiAfkKeepAlive())
        {
            return;
        }

        var now = DateTime.UtcNow;
        if ((now - this.lastAntiAfkCommandUtc).TotalSeconds < AntiAfkCommandIntervalSeconds)
        {
            return;
        }

        if (!this.TryExecuteGameCommand(AntiAfkKeepAliveCommand))
        {
            if ((now - this.lastAntiAfkFailureUtc).TotalSeconds >= AntiAfkCommandIntervalSeconds)
            {
                this.pluginLog?.Warning("Failed to dispatch the anti-AFK keepalive command while iFate automation was armed.");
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