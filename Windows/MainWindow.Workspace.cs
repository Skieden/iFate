using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private sealed record WorkspaceDestination(string Name, FontAwesomeIcon Icon, string Description);
    private static readonly WorkspaceDestination[] WorkspaceDestinations =
    [
        new("Overview", FontAwesomeIcon.ThLarge, "Live status, focused FATE and quick actions"),
        new("Zones", FontAwesomeIcon.MapMarkedAlt, "Zone picker, expansion filters and visit order"),
        new("Shopping list", FontAwesomeIcon.ShoppingCart, "Gemstone catalogue, purchase priority and vendor settings"),
        new("Run plan", FontAwesomeIcon.Tasks, "Goals, limits, finish actions, supplies and run settings"),
        new("Live FATEs", FontAwesomeIcon.Bolt, "Tracker, timers, filters and map"),
        new("Combat timelines", FontAwesomeIcon.Clock, "Imported fight timelines, live sync and mechanic reactions"),
        new("Occult encounters", FontAwesomeIcon.Bolt, "Local Critical Encounters, state, timers and routes"),
        new("Zone map", FontAwesomeIcon.MapMarkedAlt, "Game maps, live FATEs, timers and navigation paths"),
        new("Intel", FontAwesomeIcon.Search, "Sightings, rare events and discovery"),
        new("Routes", FontAwesomeIcon.MapMarkedAlt, "Route planning and travel"),
        new("Progress", FontAwesomeIcon.Tasks, "Campaigns, relics and content catalogue"),
        new("Settings", FontAwesomeIcon.SlidersH, "General, farming, combat, travel and display"),
        new("Diagnostics", FontAwesomeIcon.Heartbeat, "Runtime health, warnings and errors"),
        new("Console", FontAwesomeIcon.Terminal, "Live activity and action log"),
        new("History", FontAwesomeIcon.ChartLine, "Farming statistics and export"),
        new("Plugins", FontAwesomeIcon.Plug, "Dependencies and combat compatibility"),
        new("Release notes", FontAwesomeIcon.Newspaper, "What's new in iFate 1.9.0"),
    ];
    private string workspaceSearch = "";
    private string workspaceSettingsCategory = "General";
    private bool workspaceResetScroll;
    private DateTime workspaceMetricsAfter;
    private uint workspaceGemstones;
    private long workspaceDrawFrames;
    private string workspaceLastDrawPage = "";
    private bool workspaceDockFits;
    private Vector2 workspaceWindowSize;

    private bool UseUnifiedWorkspaceChrome => this.configuration.UseFarmingDashboard || this.configuration.UseModernWorkspace || this.configuration.UseControlPanelMode;

    private void SetWorkspacePage(string name)
    {
        this.configuration.WorkspacePage = WorkspaceDestinations.Any(p => p.Name == name) ? name : "Overview";
        this.workspaceResetScroll = true; this.configuration.Save();
    }

    private void DrawModernWorkspace(bool hasLiveData, bool hasVisibleFates, FateViewModel? selectedFate)
    {
        this.UpdateAutomationStageSnapshot();
        this.workspaceWindowSize = ImGui.GetWindowSize();
        if (!WorkspaceDestinations.Any(p => p.Name == this.configuration.WorkspacePage)) this.configuration.WorkspacePage = "Overview";
        this.DrawDashboardChromeHeader();
        var narrowRail = !ResponsiveLayout.UseSidebar(ImGui.GetContentRegionAvail().X, ImGui.GetFontSize());
        if (narrowRail)
        {
            ImGui.SetNextItemWidth(-1);
            if (ImGui.BeginCombo("##workspacePage", this.configuration.WorkspacePage))
            {
                foreach (var page in WorkspaceDestinations)
                    if (ImGui.Selectable(page.Name, page.Name == this.configuration.WorkspacePage)) this.SetWorkspacePage(page.Name);
                ImGui.EndCombo();
            }
        }
        var remaining = ImGui.GetContentRegionAvail();
        var bodyHeight = ResponsiveLayout.BodyHeight(remaining.Y, this.FarmingDockHeight(remaining.X));
        if (ImGui.BeginTable("workspaceShell", narrowRail ? 1 : 2, ImGuiTableFlags.SizingStretchProp))
        {
            try
            {
                if (!narrowRail) ImGui.TableSetupColumn("Tools", ImGuiTableColumnFlags.WidthFixed, Math.Max(150, WorkspaceDestinations.Max(p => ImGui.CalcTextSize(p.Name.ToUpperInvariant()).X) + 70));
                ImGui.TableSetupColumn("Content", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableNextRow(); ImGui.TableSetColumnIndex(0);
                if (!narrowRail)
                {
                    ImGui.BeginChild("workspaceNavigation", new Vector2(0, bodyHeight), false);
                    try { this.DrawWorkspaceNavigation(false); }
                    finally { ImGui.EndChild(); }
                    ImGui.TableSetColumnIndex(1);
                }
                ImGui.BeginChild("workspaceContent", new Vector2(0, bodyHeight), false, ImGuiWindowFlags.AlwaysUseWindowPadding);
                try
                {
                    if (this.workspaceResetScroll) { ImGui.SetScrollY(0); this.workspaceResetScroll = false; }
                    var page = WorkspaceDestinations.First(p => p.Name == this.configuration.WorkspacePage);
                    if (this.UseLcars) this.DrawLcarsSection(page.Name);
                    else ImGui.TextColored(this.DashboardAccent, page.Name.ToUpperInvariant());
                    DashboardWrappedText(this.DashboardMuted, page.Description);
                    ImGui.Spacing(); ImGui.Separator(); ImGui.Spacing();
                    switch (page.Name)
                    {
                        case "Overview": this.DrawWorkspaceOverview(hasLiveData, selectedFate); break;
                        case "Zones":
                            this.RefreshFarmingDashboardZones();
                            this.DrawFarmingDashboardZones();
                            if (this.farmingRun is not null) ImGui.TextWrapped("Stop the current run to change its zone selection and visit order.");
                            break;
                        case "Shopping list": this.DrawFarmingVendors(includeRepair: false); break;
                        case "Run plan": this.DrawFarmingBreakQuickControls(); this.DrawFarmingRunSettings(showActions: false); break;
                        case "Live FATEs":
                            this.DrawQuickFilterRow();
                            this.DrawCompanionStanceSelector();
        var snapshot = this.GetHudOverlaySnapshot();
                            var keys = this.visibleFates.Select(f => f.Key).ToHashSet();
                            var entries = FateQuickView.Sort(this.quickEntries.Where(f => keys.Contains(f.Key)).ToArray(), this.configuration.HudFateSort, 100);
                            this.DrawFarmingDashboardLive(snapshot with { Entries = entries, TotalFates = entries.Count }, selectedFate);
                            if (ImGui.CollapsingHeader("Detailed tracker and mapping")) this.DrawLiveTrackerTab(hasLiveData, hasVisibleFates, selectedFate);
                            break;
                        case "Combat timelines": this.DrawCombatTimelines(); break;
                        case "Occult encounters": this.DrawOccultEncounters(); break;
                        case "Zone map": this.DrawZoneMap(); break;
                        case "Intel": this.DrawIntelTab(); break;
                        case "Routes": this.DrawRoutePlannerTab(); break;
                        case "Progress": this.DrawContentCatalogSummary(); break;
                        case "Settings": this.DrawWorkspaceSettings(); break;
                        case "Diagnostics": this.DrawDiagnosticsTab(); break;
                        case "Console": this.DrawLiveLogsTab(compact: false); break;
                        case "History": this.DrawFarmingStatistics(); break;
                        case "Plugins": this.DrawFarmingDependencies(); break;
                        default: this.DrawWorkspaceReleaseNotes(); break;
                    }
                    this.workspaceDrawFrames++; this.workspaceLastDrawPage = page.Name;
                }
                finally { ImGui.EndChild(); }
            }
            finally { ImGui.EndTable(); }
        }
        ImGui.Separator();
        this.DrawFarmingDashboardDock();
        this.workspaceDockFits = ImGui.GetCursorScreenPos().Y <= ImGui.GetWindowPos().Y + ImGui.GetWindowSize().Y;
    }

    private void DrawWorkspaceNavigation(bool narrow)
    {
        if (!narrow)
        {
            ImGui.TextColored(this.DashboardMuted, this.UseLcars ? "SYSTEM DIRECTORY" : "WORKSPACE");
            ImGui.SetNextItemWidth(-1); ImGui.InputTextWithHint("##workspaceSearch", "Find a tool...", ref this.workspaceSearch, 100);
            ImGui.Spacing();
        }
        var matching = 0;
        var lcarsIndex = 0;
        foreach (var page in WorkspaceDestinations)
        {
            if (!narrow && !page.Name.Contains(this.workspaceSearch, StringComparison.OrdinalIgnoreCase) && !page.Description.Contains(this.workspaceSearch, StringComparison.OrdinalIgnoreCase)) continue;
            if (this.UseLcars)
            {
                if (this.DrawLcarsNavigation(page.Name, page.Icon, this.configuration.WorkspacePage == page.Name, narrow, lcarsIndex++)) this.SetWorkspacePage(page.Name);
                matching++; continue;
            }
            var origin = ImGui.GetCursorScreenPos() + new Vector2(narrow ? 6 : 0, 0);
            var width = narrow ? 42 : ImGui.GetContentRegionAvail().X;
            var selected = this.configuration.WorkspacePage == page.Name;
            ImGui.SetCursorScreenPos(origin);
            var clicked = ImGui.InvisibleButton("##workspaceNav" + page.Name, new Vector2(width, 38));
            var hover = ImGui.IsItemHovered(); var draw = ImGui.GetWindowDrawList();
            if (selected || hover)
            {
                draw.AddRectFilled(origin, origin + new Vector2(width, 38), DashboardColor(selected ? Vector4.Lerp(this.DashboardSurface, this.DashboardAccent, .23f) : this.DashboardSurface), 10);
                if (selected) draw.AddRect(origin, origin + new Vector2(width, 38), DashboardColor(this.DashboardAccent with { W = .35f }), 10);
            }
            DashboardIcon(page.Icon, origin + new Vector2(12, 11), selected ? this.DashboardText : this.DashboardMuted);
            if (!narrow) draw.AddText(origin + new Vector2(40, 10), DashboardColor(selected ? this.DashboardText : this.DashboardMuted), page.Name);
            if (hover) ImGui.SetTooltip($"{page.Name}\n{page.Description}");
            if (clicked) this.SetWorkspacePage(page.Name);
            matching++;
        }
        if (matching == 0) { ImGui.TextWrapped("No matching tools."); if (ImGui.SmallButton("Clear search")) this.workspaceSearch = ""; }
        if (!narrow) { ImGui.Spacing(); ImGui.TextColored(this.DashboardMuted, this.UseLcars ? $"LCARS  /  iFATE {this.buildVersion}" : $"iFate {this.buildVersion}  /  Workspace"); }
    }

    private void DrawWorkspaceOverview(bool hasLiveData, FateViewModel? selectedFate)
    {
        if (DateTime.UtcNow >= this.workspaceMetricsAfter)
        { this.workspaceMetricsAfter = DateTime.UtcNow.AddSeconds(1); this.workspaceGemstones = hasLiveData ? this.GetBicolorGemstoneCount() : 0; }
        var split = ResponsiveLayout.SplitOverview(ImGui.GetContentRegionAvail().X, ImGui.GetFontSize());
        if (!ImGui.BeginTable("overviewTop", split ? 2 : 1, ImGuiTableFlags.SizingStretchProp)) return;
        ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthStretch);
        if (split) ImGui.TableSetupColumn("Mini map", ImGuiTableColumnFlags.WidthFixed, Math.Clamp(ImGui.GetContentRegionAvail().X * .34f, 150, 230));
        ImGui.TableNextRow(); ImGui.TableSetColumnIndex(0);
        var zone = hasLiveData ? this.GetZoneName(this.clientState.TerritoryType) : "Log in to see live activity";
        ImGui.TextWrapped(hasLiveData ? $"Current zone: {zone}" : zone);
        ImGui.TextColored(this.DashboardMuted, $"Instance {this.clientState.Instance}  /  {this.GetCurrentPlayerLevel()} current level");
        this.DrawCompanionStanceSelector();
        var snapshot = this.GetHudOverlaySnapshot();
        var columns = ResponsiveColumns(155, 4);
        if (ImGui.BeginTable("workspaceMetrics", columns, ImGuiTableFlags.SizingStretchSame))
        {
            var metrics = new (string Label, string Value)[] { ("LIVE FATES", snapshot.TotalFates.ToString()), ("GEMSTONES", $"{this.workspaceGemstones:N0} / 1,500"), ("ROUTE", snapshot.IsRouteActive ? "Travelling" : "Idle"), ("COMBAT", snapshot.IsCombatActive ? "Engaged" : "Standby") };
            for (var i = 0; i < metrics.Length; i++)
            {
                if (i % columns == 0) ImGui.TableNextRow(); ImGui.TableSetColumnIndex(i % columns); ImGui.PushID(i);
                ImGui.PushStyleColor(ImGuiCol.ChildBg, this.DashboardSurface);
                ImGui.BeginChild("metric", new Vector2(0, DashboardCardHeight(ImGui.GetContentRegionAvail().X, metrics[i].Label, metrics[i].Value)), false, ImGuiWindowFlags.AlwaysUseWindowPadding);
                DashboardWrappedText(this.DashboardMuted, metrics[i].Label); DashboardWrappedText(this.DashboardText, metrics[i].Value);
                this.RecordDashboardCardFit("metric " + metrics[i].Label);
                ImGui.EndChild(); ImGui.PopStyleColor(); ImGui.PopID();
            }
            ImGui.EndTable();
        }
        if (split) ImGui.TableSetColumnIndex(1); else { ImGui.TableNextRow(); ImGui.TableSetColumnIndex(0); }
        this.DrawOverviewMiniMap(hasLiveData);
        ImGui.EndTable();
        ImGui.Spacing();
        this.DrawSessionDisplay();
        this.DrawFarmingBreakQuickControls();
        var shoppingNames = this.configuration.FarmingRun.TradeOrders.Where(o => o.ItemId != 0)
            .Select(o => this.dataManager.GetExcelSheet<Lumina.Excel.Sheets.Item>().GetRowOrDefault(o.ItemId)?.Name.ToString() ?? $"Item {o.ItemId}")
            .ToArray();
        ImGui.TextWrapped(shoppingNames.Length == 0
            ? "Gemstone shopping: no item selected - choose an item in the shopping list."
            : $"Gemstone shopping: {string.Join(", ", shoppingNames)} - buy at 1,500, then return to FATEs.");
        if (ImGui.Button("Gemstone shopping list", new Vector2(-1, 30))) this.SetWorkspacePage("Shopping list");
        var actionColumns = ResponsiveColumns(210, 2);
        if (ImGui.BeginTable("workspacePlanningShortcuts", actionColumns, ImGuiTableFlags.SizingStretchSame))
        {
            ImGui.TableNextRow(); ImGui.TableSetColumnIndex(0);
            if (DashboardWrappedButton("zones", "Choose zones", 36)) this.SetWorkspacePage("Zones");
            if (actionColumns == 1) { ImGui.TableNextRow(); ImGui.TableSetColumnIndex(0); } else ImGui.TableSetColumnIndex(1);
            if (DashboardWrappedButton("runPlan", "Run goals and limits", 36)) this.SetWorkspacePage("Run plan");
            ImGui.EndTable();
        }
        ImGui.Spacing();
        ImGui.PushStyleColor(ImGuiCol.ChildBg, this.DashboardSurface);
        var focusWidth = ImGui.GetContentRegionAvail().X;
        var focusDetail = selectedFate is { } selected ? $"{selected.LevelText}  /  {selected.FateTypeLabel}  /  {selected.DistanceLabel}  /  {selected.TimeRemainingLabel}" : "Choose a FATE from the live tracker to see its progress and route actions here.";
        var focusHeight = DashboardCardHeight(focusWidth, "FOCUSED FATE", selectedFate?.Name ?? "", focusDetail) + ImGui.GetFrameHeightWithSpacing() + (selectedFate is null ? 0 : 12);
        if (selectedFate is not null && ImGui.CalcTextSize("Track on map").X + ImGui.CalcTextSize("Route to FATE").X
            + ImGui.GetStyle().FramePadding.X * 4 + ImGui.GetStyle().ItemSpacing.X > focusWidth - ImGui.GetStyle().WindowPadding.X * 2)
            focusHeight += ImGui.GetFrameHeightWithSpacing();
        ImGui.BeginChild("workspaceFocus", new Vector2(0, focusHeight), false, ImGuiWindowFlags.AlwaysUseWindowPadding);
        try
        {
            ImGui.TextColored(this.DashboardAccent, "FOCUSED FATE");
            if (selectedFate is { } fate)
            {
                ImGui.TextWrapped(fate.Name);
                DashboardWrappedText(this.DashboardMuted, $"{fate.LevelText}  /  {fate.FateTypeLabel}  /  {fate.DistanceLabel}  /  {fate.TimeRemainingLabel}");
                ImGui.ProgressBar(fate.ProgressRatio, new Vector2(-1, 12), "");
                if (ImGui.Button("Track on map")) this.ActivateQuickFate(fate.Key, false);
                SameLineIfFits("Route to FATE"); ImGui.BeginDisabled(this.GetExternalFarmingOwner().Length > 0);
                if (ImGui.Button("Route to FATE")) this.ActivateQuickFate(fate.Key, true);
                ImGui.EndDisabled();
            }
            else
            {
                ImGui.TextWrapped(hasLiveData ? "Choose a FATE from the live tracker to see its progress and route actions here." : "Your live tracker appears when you log into a character.");
                if (ImGui.Button("Open live tracker")) this.SetWorkspacePage("Live FATEs");
            }
        }
        finally { this.RecordDashboardCardFit("focused FATE"); ImGui.EndChild(); ImGui.PopStyleColor(); }
        ImGui.Spacing();
        DashboardWrappedText(this.automationStage.Color, this.automationStage.Label);
        if (!string.IsNullOrWhiteSpace(this.routeActionStatus)) ImGui.TextWrapped(this.routeActionStatus);
        if (ImGui.BeginTable("workspaceShortcuts", actionColumns, ImGuiTableFlags.SizingStretchSame))
        {
            ImGui.TableNextRow(); ImGui.TableSetColumnIndex(0);
            if (DashboardWrappedButton("route", "Plan a route", 36)) this.SetWorkspacePage("Routes");
            if (actionColumns == 1) { ImGui.TableNextRow(); ImGui.TableSetColumnIndex(0); } else ImGui.TableSetColumnIndex(1);
            if (DashboardWrappedButton("goals", "Campaigns and relic goals", 36)) this.SetWorkspacePage("Progress");
            ImGui.EndTable();
        }
    }

    private void DrawWorkspaceSettings()
    {
        var categories = new[] { "General", "Farming", "Combat", "Travel", "Appearance", "Automation", "Advanced" };
        var columns = ResponsiveColumns(125, 4);
        if (ImGui.BeginTable("workspaceSettingCategories", columns, ImGuiTableFlags.SizingStretchSame))
        {
            for (var i = 0; i < categories.Length; i++)
            {
                if (i % columns == 0) ImGui.TableNextRow(); ImGui.TableSetColumnIndex(i % columns);
                var selected = this.workspaceSettingsCategory == categories[i];
                if (selected) ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Lerp(this.DashboardSurface, this.DashboardAccent, .3f));
                if (DashboardWrappedButton(categories[i], categories[i], 32)) this.workspaceSettingsCategory = categories[i];
                if (selected) ImGui.PopStyleColor();
            }
            ImGui.EndTable();
        }
        ImGui.Spacing(); ImGui.Separator(); ImGui.Spacing();
        switch (this.workspaceSettingsCategory)
        {
            case "General": this.DrawSettingsGeneralPane(); break;
            case "Farming":
                if (ImGui.Button("Choose zones and visit order")) this.SetWorkspacePage("Zones");
                this.DrawFarmingRunSettings(showActions: false); break;
            case "Combat": this.DrawCombatEngineSettings(); ImGui.Separator(); this.DrawChocoboCompanionSettings(); break;
            case "Travel": this.DrawMovementSettings(); break;
            case "Appearance": this.DrawFarmingAppearanceSettings(); this.DrawQuickViewSettings(); break;
            case "Automation": this.DrawSettingsOptInsPane(); break;
            default: this.DrawWorkspaceAdvancedPreferences(); break;
        }
    }

    private void DrawWorkspaceAdvancedPreferences()
    {
        ImGui.TextWrapped("Advanced combat integration preferences. Most users can leave these at their current values.");
        var dynamic = this.configuration.EnableIpcDynamicPreferenceUpdates;
        if (ImGui.Checkbox("Read updated combat preferences automatically", ref dynamic)) { this.configuration.EnableIpcDynamicPreferenceUpdates = dynamic; this.configuration.Save(); }
        var weight = this.configuration.IpcPreferenceWeightProbe;
        if (ImGui.SliderInt("IPC probe weight", ref weight, 0, 100)) { this.configuration.IpcPreferenceWeightProbe = weight; this.configuration.Save(); }
        if (ImGui.Button("Write integration preferences"))
        {
            try
            {
                var path = System.IO.Path.Combine(this.pluginInterface.ConfigDirectory.FullName, "ipc_preferences.json");
                System.IO.File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new { ProbeWeight = weight, EnableDynamic = dynamic }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
                this.ShowToast("Integration preferences saved.", 2200);
            }
            catch (Exception ex) { this.ReportRuntimeError("IPCPrefs", "Could not write integration preferences.", ex); }
        }
        var modern = this.configuration.UseModernWorkspace;
        if (ImGui.Checkbox("Use redesigned workspace", ref modern)) { this.configuration.UseModernWorkspace = modern; this.configuration.Save(); }
    }

    private static readonly Lazy<string[]> ReleaseNoteLines = new(() =>
    {
        using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("iFate.ReleaseNotes");
        if (stream is null) return ["Release notes are unavailable in this build."];
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n');
    });

    private void DrawWorkspaceReleaseNotes()
    {
        foreach (var raw in ReleaseNoteLines.Value)
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                ImGui.Spacing();
                ImGui.Separator();
                ImGui.TextColored(this.DashboardAccent, line[3..]);
            }
            else if (string.IsNullOrWhiteSpace(line)) ImGui.Spacing();
            else ImGui.TextWrapped(line);
        }
    }
}
