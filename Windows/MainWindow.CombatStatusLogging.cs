namespace iFate.Windows;

public sealed partial class MainWindow
{
    internal bool TryLogCombatStatus(DateTime lastStatusUtc, double throttleSeconds, string message, bool warning)
    {
        var logger = this.pluginLog;
        return this.combatStatusLog.TryLog(
            logInformation: text => logger?.Information(text),
            logWarning: text => logger?.Warning(text),
            lastStatusUtc,
            throttleSeconds,
            message,
            warning);
    }
}
