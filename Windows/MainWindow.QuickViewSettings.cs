using Dalamud.Bindings.ImGui;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private void DrawQuickViewSettings()
    {
        if (!ImGui.TreeNode("Compact FATE helper")) return;
        ImGui.TextWrapped("Use /ifate helper to open the live list. Click a FATE to track it on the map; Go uses the existing route planner.");
        ImGui.TextWrapped("The compact overlay shows current-job XP and current-zone Shared FATE rank/ETA. Hover progress or shortened FATE/status text for details; sorting and Relic controls are under ...");
        var rows = Math.Clamp(this.configuration.HudFateLimit, 1, 30);
        if (ImGui.SliderInt("Visible FATEs", ref rows, 1, 30)) { this.configuration.HudFateLimit = rows; this.configuration.Save(); }
        var compass = this.configuration.HudShowCompass;
        if (ImGui.Checkbox("Direction arrows", ref compass)) { this.configuration.HudShowCompass = compass; this.configuration.Save(); }
        var currency = this.configuration.HudShowCurrency;
        if (ImGui.Checkbox("Gemstones and company seals", ref currency)) { this.configuration.HudShowCurrency = currency; this.configuration.Save(); }
        var forlorn = this.configuration.HudForlornAlert;
        if (ImGui.Checkbox("Notify when a Forlorn appears nearby", ref forlorn)) { this.configuration.HudForlornAlert = forlorn; this.configuration.Save(); }
        var quiet = this.configuration.HudQuietSpawnAlert;
        if (ImGui.Checkbox("Notify when a FATE appears after a quiet period", ref quiet)) { this.configuration.HudQuietSpawnAlert = quiet; this.configuration.Save(); }
        if (quiet)
        {
            var seconds = Math.Clamp(this.configuration.HudQuietSeconds, 15, 3600);
            if (ImGui.SliderInt("Quiet period (seconds)", ref seconds, 15, 3600)) { this.configuration.HudQuietSeconds = seconds; this.configuration.Save(); }
        }
        ImGui.TreePop();
    }
}
