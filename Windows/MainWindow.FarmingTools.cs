using System.Numerics;
using System.Text.Json;
using Dalamud.Bindings.ImGui;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private bool farmingToolsOpen;
    private string farmingToolsPage = "Run";
    private string farmingExportStatus = "";

    private void DrawFarmingTools()
    {
        if (!this.farmingToolsOpen) return;
        ImGui.SetNextWindowSize(new Vector2(680, 600), ImGuiCond.FirstUseEver);
        if (ImGui.Begin("iFate farming tools", ref this.farmingToolsOpen))
        {
            foreach (var page in new[] { "Run", "History", "Dependencies", "Changelog", "About" })
            { if (ImGui.SmallButton(page)) this.farmingToolsPage = page; ImGui.SameLine(); }
            ImGui.NewLine(); ImGui.Separator();
            switch (this.farmingToolsPage)
            {
                case "Run": this.DrawFarmingRunSettings(); break;
                case "History": this.DrawFarmingStatistics(); break;
                case "Dependencies": this.DrawFarmingDependencies(); break;
                case "Changelog":
                    ImGui.TextWrapped("0.2.9: Yield to active Auto FATE runs, skip level-ineligible continuous candidates, and close journal readers before retention replacement.\n\n0.2.8: Automatic relic, Shared FATE and Yo-kai plans; gemstone catalogue, spending policies and multi-vendor trips; collection pickup and hand-ins; recovery, filters and pull limits; scheduled breaks; invite handling and staff alerts; temporary BossMod strategies; consumable fallbacks; appearance and farming-control translations.");
                    break;
                default:
                    ImGui.TextWrapped("iFate by Shi. Farming extensions independently implemented using public API documentation and Auto FATE Grind / FATE Autopilot feature catalogues. No Auto FATE binary is loaded by iFate. Farming-control translations are machine generated and can be corrected in Resources/FarmingLanguages.");
                    break;
            }
        }
        ImGui.End();
    }

    private void DrawFarmingStatistics()
    {
        var history = this.configuration.FarmingRun.History;
        var seconds = history.Sum(r => r.ActiveSeconds); var count = history.Sum(r => r.Fates);
        ImGui.TextUnformatted($"Saved runs: {history.Count} | FATEs: {count} | Active hours: {seconds / 3600:F1} | FATEs/hour: {(seconds > 0 ? count * 3600 / seconds : 0):F1}");
        if (ImGui.Button(this.FarmingLabel("Export run history as JSON")))
        {
            try
            {
                var directory = this.pluginInterface.GetPluginConfigDirectory(); System.IO.Directory.CreateDirectory(directory);
                var path = System.IO.Path.Combine(directory, $"farming-history-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
                System.IO.File.WriteAllText(path, JsonSerializer.Serialize(history, new JsonSerializerOptions { WriteIndented = true }));
                this.farmingExportStatus = path;
            }
            catch (Exception ex) { this.farmingExportStatus = $"Export failed: {ex.Message}"; }
        }
        ImGui.TextWrapped(this.farmingExportStatus);
        foreach (var run in history) ImGui.TextWrapped($"{run.EndedUtc.ToLocalTime():g} | {run.Fates} FATEs | {run.ActiveSeconds / 60:F0} active minutes | {run.Result}");
    }

    private void DrawFarmingDependencies()
    {
        ImGui.TextUnformatted($"Navigation: {(this.MovementAutomation.movementIpc.IsVnavmeshReady() ? "ready" : "unavailable or building mesh")}");
        ImGui.TextUnformatted($"BossMod: {(this.bossModIpc.IsAvailable() ? "IPC available" : "unavailable")}");
        ImGui.TextWrapped($"TextAdvance (required): {(this.textAdvance.Available ? this.textAdvance.Status : "Install/enable TextAdvance before starting automation")}");
        this.DrawCombatBackendCompatibilitySummary();
        ImGui.TextWrapped("vnavmesh provides navigation. Use standard BossMod or RSR for combat; Adaptive chooses between them. Lifestream is optional for travel. Companion stance and upkeep are built into iFate.");
        ImGui.Separator();
        ImGui.TextUnformatted("Plugin repositories");
        ImGui.TextWrapped("Copy the installation repository URL into /xlsettings > Experimental > Custom Plugin Repositories, save, then install the plugin through /xlplugins.");
        this.DrawPluginRepositoryLink("vnavmesh", "Required for automated movement", "https://github.com/awgil/ffxiv_navmesh", "https://puni.sh/api/repository/veyn");
        this.DrawPluginRepositoryLink("BossMod", "Standard BossMod - combat alternative to RSR", "https://github.com/awgil/ffxiv_bossmod", "https://puni.sh/api/repository/veyn");
        this.DrawPluginRepositoryLink("Rotation Solver Reborn (RSR)", "Full job rotation - combat alternative to BossMod", "https://github.com/FFXIV-CombatReborn/RotationSolverReborn", "https://raw.githubusercontent.com/FFXIV-CombatReborn/CombatRebornRepo/main/pluginmaster.json");
        this.DrawPluginRepositoryLink("Lifestream", "Optional travel and inn journey", "https://github.com/NightmareXIV/Lifestream", "https://github.com/NightmareXIV/MyDalamudPlugins/raw/main/pluginmaster.json");
        this.DrawPluginRepositoryLink("TextAdvance", "Required for automation; NPC dialogue, request filling and hand-over", "https://github.com/NightmareXIV/TextAdvance", "https://github.com/NightmareXIV/MyDalamudPlugins/raw/main/pluginmaster.json");
        ImGui.Separator();
        if (ImGui.Button(this.FarmingLabel("Open Dalamud plugin installer"))) this.TryExecuteGameCommand("/xlplugins");
        ImGui.TextWrapped("Use the plugin installer to install or enable missing dependencies, then return here to check readiness.");
    }
    private void DrawPluginRepositoryLink(string name, string purpose, string sourceUrl, string repositoryUrl)
    {
        ImGui.PushID(name);
        try
        {
            ImGui.Spacing();
            ImGui.TextColored(this.DashboardAccent, name);
            ImGui.TextWrapped(purpose);
            ImGui.TextWrapped($"Install repository: {repositoryUrl}");
            if (ImGui.Button("Copy repository URL")) ImGui.SetClipboardText(repositoryUrl);
            ImGui.SameLine();
            if (ImGui.Button("Open source")) Dalamud.Utility.Util.OpenLink(sourceUrl);
            ImGui.TextWrapped(sourceUrl);
        }
        finally { ImGui.PopID(); }
    }
}
