namespace iFate.Services.Combat;

internal sealed class CombatStatusLogService
{
    public bool TryLog(
        Action<string> logInformation,
        Action<string> logWarning,
        DateTime lastStatusUtc,
        double throttleSeconds,
        string message,
        bool warning)
    {
        if ((DateTime.UtcNow - lastStatusUtc).TotalSeconds < throttleSeconds)
        {
            return false;
        }

        if (warning)
        {
            logWarning(message);
        }
        else
        {
            logInformation(message);
        }

        return true;
    }
}
