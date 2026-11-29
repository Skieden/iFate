namespace iFate.Services;

public static class CompanionMaintenancePolicy
{
    public static bool Allows(ChocoboCompanionSettings settings, bool running, bool paused, bool onBreak, bool inFate, bool travelling)
        => settings.Enabled && running && !paused && !onBreak
            && (inFate || (travelling ? settings.BetweenFates : settings.WhileWaiting));
}
