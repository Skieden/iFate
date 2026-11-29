using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Numerics;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using Dalamud.Bindings.ImGui;
using Dalamud.Data;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.Command;
using Dalamud.Game.Gui.NamePlate;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using iFate;
using iFate.Content;
using iFate.Services;
using iFate.Services.Combat;
using iFate.Services.Combat.Backends;
using iFate.Services.Persistence;
using Lumina.Excel.Sheets;
using static iFate.Windows.FateDisplayHelpers;
using Telepo = FFXIVClientStructs.FFXIV.Client.Game.UI.Telepo;

namespace iFate.Windows;

public sealed partial class MainWindow : Window, IDisposable
{
    private void DrawManualMappingPanel()
    {
        if (!this.BeginCollapsiblePanel("iFateManualMapping", "Manual mapping (pending completions)", new Vector2(0f, 220f)))
        {
            return;
        }

        var pending = this.configuration.FateCompletions.Where(c => !c.Applied).ToList();
        ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), $"Pending completions: {pending.Count}");

        if (pending.Count == 0)
        {
            ImGui.TextUnformatted("No pending completions.");
            EndCollapsiblePanel();
            return;
        }

        if (ImGui.InputText("Filter entries", ref this.manualMappingFilter, 128))
        {
            // no-op; keep filter live
        }

        ImGui.BeginChild("ManualMappingList", new Vector2(0f, 140f), true);
        var entries = FateContentCatalog.AllEntries();

        for (var i = 0; i < pending.Count; ++i)
        {
            var rec = pending[i];
            ImGui.PushID(i);
            ImGui.TextUnformatted(rec.Name);
            ImGui.SameLine();
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"(T{rec.TerritoryTypeRowId})");

            ImGui.SameLine();
            if (ImGui.SmallButton("Map"))
            {
                ImGui.OpenPopup($"map_popup_{i}");
            }

            if (ImGui.BeginPopup($"map_popup_{i}"))
            {
                ImGui.TextUnformatted("Select a matching catalog entry:\n");
                ImGui.Separator();

                var localFilter = this.manualMappingFilter ?? string.Empty;
                var matches = string.IsNullOrWhiteSpace(localFilter)
                    ? entries
                    : entries.Where(e => e.Title.Contains(localFilter, StringComparison.OrdinalIgnoreCase) || e.ZoneName.Contains(localFilter, StringComparison.OrdinalIgnoreCase)).ToArray();

                // show top matches (limit to 60 to avoid huge lists)
                var shown = 0;
                foreach (var entry in matches)
                {
                    var selected = this.manualMappingSelections.TryGetValue(rec.Key, out var pk) && pk == entry.ProgressKey;
                    if (ImGui.Selectable($"{entry.Title}  —  {entry.ZoneName}", selected))
                    {
                        this.manualMappingSelections[rec.Key] = entry.ProgressKey;
                    }

                    if (++shown >= 60) break;
                }

                ImGui.Separator();
                ImGui.BeginDisabled(!this.manualMappingSelections.TryGetValue(rec.Key, out var selKey) || string.IsNullOrEmpty(selKey));
                if (ImGui.Button("Apply mapping"))
                {
                    var chosen = entries.FirstOrDefault(e => string.Equals(e.ProgressKey, selKey, StringComparison.Ordinal));
                    if (chosen is not null)
                    {
                        this.ApplyDetectedCompletionToEntry(rec, chosen, this.configuration.AutoTrackOnApply);
                        ImGui.CloseCurrentPopup();
                    }
                }
                ImGui.EndDisabled();

                if (ImGui.Button("Cancel")) ImGui.CloseCurrentPopup();
                ImGui.EndPopup();
            }

            ImGui.PopID();
        }

        ImGui.EndChild();
        EndCollapsiblePanel();
    }
}
