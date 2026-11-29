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
    private void DrawLiveTrackerTab(bool hasLiveData, bool hasVisibleFates, FateViewModel? selectedFate)
    {
        if (!hasLiveData)
        {
            ImGui.TextWrapped("Log into a character to let iFate read live FATE data.");
            return;
        }

        if (!hasVisibleFates)
        {
            List<string> activeFilters = [];
            if (this.configuration.ShowOnlyBonusFates)
            {
                activeFilters.Add("Bonus only");
            }

            if (this.configuration.ShowOnlyLikelyBossFates)
            {
                activeFilters.Add("Likely boss only");
            }

            if (this.configuration.ShowOnlyFarmPriority)
            {
                activeFilters.Add("Shared / farm lane only");
            }

            if (activeFilters.Count > 0)
            {
                ImGui.TextWrapped($"No active FATEs match any enabled filter in this territory. Active filters: {string.Join(", ", activeFilters)}.");
                if (ImGui.Button("Reset live-tracker filters"))
                {
                    this.ResetLiveFateFilters();
                }
            }
            else
            {
                ImGui.TextWrapped("No active FATEs match your current filters in this territory right now.");
            }

            return;
        }

        var useSplitLayout = selectedFate is not null && !this.UseCompactLayout(1260f);
        if (useSplitLayout && ImGui.BeginTable("iFateLiveTrackerLayout", 2, ImGuiTableFlags.SizingStretchProp))
        {
            var availableWidth = Math.Max(760f, ImGui.GetContentRegionAvail().X);
            ImGui.TableSetupColumn("Focus", ImGuiTableColumnFlags.WidthFixed, Math.Clamp(availableWidth * 0.42f, 400f, 520f));
            ImGui.TableSetupColumn("Tracker", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableNextRow();

            ImGui.TableSetColumnIndex(0);
            ImGui.BeginChild("iFateLiveTrackerFocusPane", new Vector2(0f, 0f), false);
            this.DrawGuidancePanel(selectedFate!);
            ImGui.Spacing();
            this.DrawAutomationStageBoard();
            ImGui.Spacing();
            this.DrawRouteBoard(selectedFate);
            ImGui.EndChild();

            ImGui.TableSetColumnIndex(1);
            this.DrawFateTable();
            ImGui.EndTable();
            return;
        }

        if (selectedFate is not null)
        {
            this.DrawGuidancePanel(selectedFate);
            ImGui.Spacing();
            this.DrawRouteBoard(selectedFate);
            ImGui.Spacing();

            if (this.UseCompactLayout(920f))
            {
                this.DrawAutomationStageBoard();
                ImGui.Spacing();
            }
        }

        this.DrawFateTable();
    }

    private void DrawIntelTab()
    {
        if (!ImGui.BeginTabBar("iFateIntelTabs"))
        {
            return;
        }

        if (ImGui.BeginTabItem("Planning"))
        {
            this.DrawPlanningTab();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("Route Planner"))
        {
            this.DrawRoutePlannerTab();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("Sightings"))
        {
            this.DrawSightingsTab();
            ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
    }
}
