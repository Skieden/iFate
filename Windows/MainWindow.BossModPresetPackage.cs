using Dalamud.Bindings.ImGui;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private string bundledPresetStatus = "";
    private void DrawBundledBossModPreset()
    {
        ImGui.BeginDisabled(this.HasAnyActiveAutomationSession());
        try
        {
            if (ImGui.Button("Install and select iFate combat preset"))
            {
                var name = IFateBossModPreset.Name;
                var exists = this.bossModIpc.TryGetPreset(name, out _);
                if ((exists || this.bossModIpc.CreatePreset(IFateBossModPreset.Create()))
                    && this.bossModIpc.TryGetPreset(name, out var json)
                    && IFateBossModPreset.Contains(json, IFateBossModPreset.Module(this.objectTable.LocalPlayer?.ClassJob.RowId ?? 0)))
                {
                    this.configuration.BossModCombatPresetName = name; this.configuration.Save();
                    this.bundledPresetStatus = "iFate preset selected for the next handoff. Existing presets are preserved.";
                    this.bossModPresetListAfter = DateTime.MinValue;
                }
                else this.bundledPresetStatus = "Standard BossMod preset API or the current job module is unavailable. Existing presets were preserved.";
            }
        }
        finally { ImGui.EndDisabled(); }
        ImGui.TextWrapped(this.bundledPresetStatus);
    }

    private string PrepareBossModSessionPreset(FateInteractionState interaction, string original)
    {
        if (!this.bossModIpc.TryGetPreset(original, out var json)) return original;
        try
        {
            var name = "iFate session " + Guid.NewGuid().ToString("N");
            if (!this.bossModIpc.CreatePreset(IFateBossModPreset.Clone(json, name))) return original;
            if (!this.bossModIpc.TryGetPreset(name, out var actual)
                || !IFateBossModPreset.Contains(actual, IFateBossModPreset.FateHelper)
                || !IFateBossModPreset.Contains(actual, IFateBossModPreset.Movement))
            { this.bossModIpc.DeletePreset(name); return original; }
            interaction.BossModOwnedPreset = name;
            return name;
        }
        catch (Exception ex) { this.pluginLog.Warning(ex, "BossMod session preset preparation failed."); return original; }
    }

    private void DeleteBossModSessionPreset(FateInteractionState interaction)
    {
        var name = interaction.BossModOwnedPreset;
        if (name.Length == 0) return;
        if (this.bossModIpc.TryGetActivePreset(out var active) && active != name && this.bossModIpc.DeletePreset(name))
            interaction.BossModOwnedPreset = "";
    }
}
