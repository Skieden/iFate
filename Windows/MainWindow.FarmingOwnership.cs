using System.Reflection;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private DateTime farmingExternalCheckAfter;
    private string farmingExternalOwner = "";
    private bool farmingExternalProbeWarned;

    private string GetExternalFarmingOwner()
    {
        if (DateTime.UtcNow < this.farmingExternalCheckAfter) return this.farmingExternalOwner;
        this.farmingExternalCheckAfter = DateTime.UtcNow.AddSeconds(1);
        this.farmingExternalOwner = "";
        const BindingFlags properties = BindingFlags.Public | BindingFlags.NonPublic;
        // Auto FATE exposes no public run-state IPC. Inspect only its known managed properties;
        // never start/stop its controller or mistake an idle, loaded plugin for a running farmer.
        foreach (var plugin in this.pluginInterface.InstalledPlugins.Where(p => p.IsLoaded && p.InternalName is "AutoFateGrind" or "FateAutopilot"))
        {
            try
            {
                var assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == plugin.InternalName);
                var type = assembly?.GetType("AutoFateGrind.Plugin");
                var instance = type?.GetProperty("Instance", properties | BindingFlags.Static)?.GetValue(null);
                var controller = type?.GetProperty("Controller", properties | BindingFlags.Instance)?.GetValue(instance);
                if (controller is null) continue;
                if (iFate.Services.ExternalFarmingState.OwnsFarming(controller))
                { this.farmingExternalOwner = plugin.InternalName; break; }
            }
            catch (Exception ex)
            {
                if (!this.farmingExternalProbeWarned) { this.farmingExternalProbeWarned = true; this.pluginLog.Warning(ex, "Could not inspect external FATE controller state."); }
            }
        }
        return this.farmingExternalOwner;
    }

    private bool YieldFarmingToExternalController()
    {
        var owner = this.GetExternalFarmingOwner();
        if (owner.Length == 0) return false;
        if (this.configuration.EnableContinuousFateAutomation || this.continuousFateSessionArmed)
        {
            if (this.farmingRun is { IsPaused: false }) this.PauseFarmingRun();
            else if (this.HasAnyActiveAutomationSession()) this.StopEverythingFromUi($"Yielding farming to {owner}");
            else this.DisableContinuousFateAutomation();
            this.farmingRunStatus = $"{owner} is farming. Stop its run before starting iFate; iFate tracking remains available.";
            this.pluginLog.Information("{Status}", this.farmingRunStatus);
        }
        return true;
    }
}
