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
    private void TriggerBulkApplyFromToolbar()
    {
        if (this.configuration.DisableApplyFeature)
        {
            this.RecordManualActivity("Completions", "Bulk apply requested", "Bulk apply is disabled by configuration.");
            this.pluginLog?.Information("Bulk apply requested but disabled by configuration.");
            try { this.ShowToast("Apply feature is disabled.", 3000, new Vector4(0.9f, 0.55f, 0.2f, 1f)); } catch { }
            return;
        }

        var pending = this.configuration.FateCompletions.Where(completion => !completion.Applied).ToList();
        if (pending.Count == 0)
        {
            this.RecordManualActivity("Completions", "Bulk apply requested", "No ready completions were available to apply.");
            this.pluginLog?.Information("No ready completions to apply.");
        }
        else
        {
            this.ApplyAllPendingCompletions(this.configuration.AutoTrackOnApply, ActivityJournalOrigin.Manual);
        }
    }

    private void DrawTopToolbarActions(FateViewModel? selectedFate, bool compactToolbar)
    {
        var nearestAetheryte = selectedFate is null ? null : this.GetNearestAetheryteHint(selectedFate);

        if (compactToolbar)
        {
            if (ImGui.BeginTable("iFateTopToolbarActionsCompact", 5, ImGuiTableFlags.SizingStretchSame))
            {
                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                ImGui.BeginDisabled(selectedFate is null);
                if (ImGui.Button("Map", new Vector2(-1f, 0f)) && selectedFate is not null)
                {
                    this.OpenFateOnMap(selectedFate);
                }
                ImGui.EndDisabled();

                ImGui.TableNextColumn();
                ImGui.BeginDisabled(selectedFate is null || nearestAetheryte is null);
                if (ImGui.Button("TP", new Vector2(-1f, 0f)) && nearestAetheryte is not null)
                {
                    this.TeleportToNearestAetheryte(nearestAetheryte);
                }
                ImGui.EndDisabled();
                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip(nearestAetheryte is null
                        ? "No unlocked main aetheryte was found for this territory."
                        : $"Teleport to {nearestAetheryte.Name} for {nearestAetheryte.GilCost} gil.");
                }

                ImGui.TableNextColumn();
                ImGui.BeginDisabled(selectedFate is null);
                if (ImGui.Button("Route", new Vector2(-1f, 0f)) && selectedFate is not null)
                {
                    this.StartRouteToFate(selectedFate);
                }
                ImGui.EndDisabled();

                ImGui.TableNextColumn();
                if (this.DrawStopButton("Stop", new Vector2(-1f, 0f)))
                {
                    this.StopRouteFromUi();
                }

                ImGui.TableNextColumn();
                if (ImGui.Button("Apply", new Vector2(-1f, 0f)))
                {
                    this.TriggerBulkApplyFromToolbar();
                }

                ImGui.EndTable();
            }

            var compactTrackOnApply = this.configuration.AutoTrackOnApply;
            if (ImGui.Checkbox("Track completions on apply", ref compactTrackOnApply))
            {
                this.configuration.AutoTrackOnApply = compactTrackOnApply;
                this.configuration.Save();
            }

            if (selectedFate is not null)
            {
                ImGui.SameLine();
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Focused: {selectedFate.Name}");
            }

            return;
        }

        ImGui.BeginGroup();
        var buttonSize = new Vector2(78f, 28f);

        ImGui.PushID("TopActions");
        ImGui.BeginDisabled(selectedFate is null);
        if (ImGui.Button("Map", buttonSize) && selectedFate is not null)
        {
            this.OpenFateOnMap(selectedFate);
        }
        ImGui.SameLine();

        ImGui.EndDisabled();
        ImGui.BeginDisabled(selectedFate is null || nearestAetheryte is null);
        if (ImGui.Button("TP", buttonSize) && nearestAetheryte is not null)
        {
            this.TeleportToNearestAetheryte(nearestAetheryte);
        }
        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(nearestAetheryte is null
                ? "No unlocked main aetheryte was found for this territory."
                : $"Teleport to {nearestAetheryte.Name} for {nearestAetheryte.GilCost} gil.");
        }
        ImGui.EndDisabled();
        ImGui.SameLine();

        ImGui.BeginDisabled(selectedFate is null);

        if (ImGui.Button("Route", buttonSize) && selectedFate is not null)
        {
            this.StartRouteToFate(selectedFate);
        }
        ImGui.EndDisabled();
        ImGui.SameLine();

        if (this.DrawStopButton("Stop", buttonSize))
        {
            this.StopRouteFromUi();
        }
        ImGui.SameLine();

        if (ImGui.Button("Apply Mapped", new Vector2(120f, 28f)))
        {
            this.TriggerBulkApplyFromToolbar();
        }

        ImGui.SameLine();
        var wideTrackOnApply = this.configuration.AutoTrackOnApply;
        if (ImGui.Checkbox("Track", ref wideTrackOnApply))
        {
            this.configuration.AutoTrackOnApply = wideTrackOnApply;
            this.configuration.Save();
        }

        ImGui.PopID();
        ImGui.EndGroup();
    }

    private void DrawStatusBar()
    {
        var territory = this.clientState.TerritoryType;
        var instance = this.clientState.Instance;
        var partySize = this.GetPartySize();
        var diagnosticSummary = this.diagnostics.GetSummary();
        var compactStatus = this.UseCompactLayout(1040f);
        var statusHeight = compactStatus ? 82f : (this.configuration.CompactWindow ? 96f : 120f);

        if (!this.BeginCollapsiblePanel("iFateStatus", "Session status", new Vector2(0f, statusHeight)))
        {
            return;
        }

        ImGui.TextUnformatted(this.playerState.CharacterName.Length > 0 ? this.playerState.CharacterName : "Adventurer");
        var completed = this.configuration.FateCompletions?.Count ?? 0;
        if (!compactStatus)
        {
            ImGui.SameLine();
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"World {this.playerState.CurrentWorld.RowId}");
        }

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            compactStatus
                ? $"World {this.playerState.CurrentWorld.RowId}  |  T{territory}  |  I{instance}"
                : $"Territory {territory}  |  Instance {instance}  |  Matching FATEs {this.visibleFates.Count}  |  Party {partySize}");
        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            compactStatus
                ? $"FATEs {this.visibleFates.Count}  |  Party {partySize}  |  Completed {completed}"
                : $"Completed FATEs {completed}");

        if (this.configuration.ShowZoneBanner)
        {
            ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), this.configuration.EnablePartyAwareRouting
                ? "Priority scoring is using your live position, recent territory memory, and current party size."
                : "Priority scoring is using your live position and recent territory memory.");
        }

        if (diagnosticSummary.TotalCount == 0)
        {
            ImGui.TextColored(new Vector4(0.44f, 0.86f, 0.58f, 1f), "Diagnostics clean for this session.");
        }
        else
        {
            var summaryColor = diagnosticSummary.ErrorCount > 0
                ? GetDiagnosticSeverityColor(RuntimeDiagnosticSeverity.Error)
                : GetDiagnosticSeverityColor(RuntimeDiagnosticSeverity.Warning);
            ImGui.TextColored(summaryColor, $"Diagnostics {diagnosticSummary.ErrorCount} error(s)  |  {diagnosticSummary.WarningCount} warning(s)  |  {diagnosticSummary.InfoCount} info");
            var latestStatus = this.BuildDiagnosticStatusLine(diagnosticSummary);
            if (!string.IsNullOrWhiteSpace(latestStatus))
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), latestStatus);
            }
        }

        EndCollapsiblePanel();
    }

    private void DrawTopToolbar(FateViewModel? selectedFate)
    {
        var compactToolbar = this.UseCompactLayout(1080f);
        var toolbarHeight = compactToolbar ? 126f : 82f;
        if (!this.BeginCollapsiblePanel("iFateTopToolbar", "Quick actions", new Vector2(0f, toolbarHeight), bordered: false))
        {
            return;
        }

        if (!compactToolbar && ImGui.BeginTable("iFateTopToolbarTable", 2, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), this.configuration.PreferredGreeting);
            ImGui.SameLine();
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Build {this.buildVersion}");
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Live FATE activity in your current zone - quick actions below.");
            this.DrawTopToolbarUtilityButtons(compactToolbar: false);

            ImGui.TableSetColumnIndex(1);
            this.DrawTopToolbarActions(selectedFate, compactToolbar: false);
            ImGui.EndTable();
            EndCollapsiblePanel();
            return;
        }

        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), this.configuration.PreferredGreeting);
        ImGui.SameLine();
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Build {this.buildVersion}");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), "Focused route actions and bulk progress tools.");
        this.DrawTopToolbarUtilityButtons(compactToolbar: true);
        ImGui.Spacing();
        this.DrawTopToolbarActions(selectedFate, compactToolbar: true);
        EndCollapsiblePanel();
    }

    private void DrawTopToolbarUtilityButtons(bool compactToolbar)
    {
        this.DrawWindowModeToggleButton(fullWidth: compactToolbar);
    }

    // Compact quick-filter row for easier access to common filters
    private void DrawQuickFilterRow()
    {
        var filterColumns = this.UseCompactLayout(960f) ? 3 : 5;
        var filterHeight = filterColumns <= 3 ? 72f : 48f;
        if (!this.BeginCollapsiblePanel("iFateQuickFilters", "Live filters", new Vector2(0f, filterHeight), bordered: false))
        {
            return;
        }

        if (ImGui.BeginTable("iFateQuickFiltersGrid", filterColumns, ImGuiTableFlags.SizingStretchSame))
        {
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            var bonusOnly = this.configuration.ShowOnlyBonusFates;
            if (ImGui.Checkbox("Bonus", ref bonusOnly))
            {
                this.configuration.ShowOnlyBonusFates = bonusOnly;
                this.configuration.Save();
            }

            ImGui.TableNextColumn();
            var bossOnly = this.configuration.ShowOnlyLikelyBossFates;
            if (ImGui.Checkbox("Boss", ref bossOnly))
            {
                this.configuration.ShowOnlyLikelyBossFates = bossOnly;
                this.configuration.Save();
            }

            ImGui.TableNextColumn();
            var farmOnly = this.configuration.ShowOnlyFarmPriority;
            if (ImGui.Checkbox("Farm", ref farmOnly))
            {
                this.configuration.ShowOnlyFarmPriority = farmOnly;
                this.configuration.Save();
            }

            ImGui.TableNextColumn();
            var preferFarmPriority = this.configuration.PreferFarmPrioritySorting;
            if (ImGui.Checkbox("Prioritize", ref preferFarmPriority))
            {
                this.configuration.PreferFarmPrioritySorting = preferFarmPriority;
                this.configuration.Save();
            }

            ImGui.TableNextColumn();
            if (ImGui.SmallButton("Reset"))
            {
                this.configuration.ShowOnlyBonusFates = false;
                this.configuration.ShowOnlyLikelyBossFates = false;
                this.configuration.ShowOnlyFarmPriority = false;
                this.configuration.PreferFarmPrioritySorting = false;
                this.configuration.Save();
            }

            ImGui.EndTable();
        }

        EndCollapsiblePanel();
    }

    private void DrawGuidancePanel(FateViewModel fate)
    {
        var guidanceHeight = this.configuration.CompactWindow ? 126f : 150f;
        if (!this.BeginCollapsiblePanel("iFateGuidance", "Focused FATE briefing", new Vector2(0f, guidanceHeight)))
        {
            return;
        }

        ImGui.TextColored(fate.UrgencyColor, fate.UrgencyLabel);
        ImGui.SameLine();
        ImGui.TextUnformatted(this.FormatFarmingFateName(fate));
        ImGui.SameLine(0f, 8f);
        ImGui.TextColored(GetFateTypeColor(fate.Behavior), $"[{fate.FateTypeLabel}]");

        if (!string.IsNullOrEmpty(fate.ZoneName))
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), fate.ZoneName);
        }

        ImGui.TextWrapped(BuildRouteSummary(fate));
        ImGui.TextWrapped(BuildEngageSummary(fate));

        var tags = BuildTagLine(fate);
        if (!string.IsNullOrEmpty(tags))
        {
            ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), tags);
        }

        if (this.configuration.EnableDebugDetails)
        {
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Priority {fate.PriorityScore}  |  Distance {fate.Distance:0}y  |  Remaining {fate.TimeRemainingSeconds}s");
        }

        EndCollapsiblePanel();
    }
}
