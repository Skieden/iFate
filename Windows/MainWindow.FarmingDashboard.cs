using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using iFate.Services;
using Lumina.Excel.Sheets;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private string farmingDashboardPage = "Grind";
    private string farmingDashboardSearch = "";
    private int farmingDashboardExpansion = -1;
    private bool farmingDashboardUnlockedOnly = true;
    private bool farmingDashboardResetScroll;
    private DateTime farmingDashboardRefresh;
    private List<DashboardZone> farmingDashboardZones = [];
    private readonly HashSet<uint> farmingDashboardUnlocked = [];
    private long farmingDashboardDrawFrames;
    private string farmingDashboardLastDrawPage = "";
    private Vector2 farmingDashboardWindowSize;
    private bool farmingDashboardDockFits;
    private Vector4 DashboardMuted => this.UseLcars ? LcarsPalette.Muted : this.configuration.FarmingRun.LightTheme ? new(.36f, .39f, .46f, 1) : new(.56f, .59f, .64f, 1);
    private Vector4 DashboardAccent => this.UseLcars ? LcarsPalette.Amber : FarmingThemePalette.Accent(this.configuration.FarmingRun.Theme, this.configuration.FarmingRun.LightTheme);
    private static readonly string[] DashboardExpansions = ["A Realm Reborn", "Heavensward", "Stormblood", "Shadowbringers", "Endwalker", "Dawntrail"];
    private sealed record DashboardZone(uint Id, string Name, int Expansion);

    private void ShowFarmingDashboardPage(string page)
    {
        this.configuration.UseFarmingDashboard = false;
        this.configuration.UseModernWorkspace = true;
        this.configuration.UseControlPanelMode = false;
        this.SetWorkspacePage(page switch { "Plugins" => "Plugins", "History" => "History", "Changelog" => "Release notes", _ => "Settings" });
        this.IsOpen = true;
    }
    private void DrawFarmingDashboard(FateViewModel? selectedFate)
    {
        this.UpdateAutomationStageSnapshot();
        this.RefreshFarmingDashboardZones();
        this.farmingDashboardWindowSize = ImGui.GetWindowSize();
        this.DrawDashboardChromeHeader();
        var available = ImGui.GetContentRegionAvail();
        var footerHeight = this.FarmingDockHeight(available.X);
        var bodyHeight = Math.Max(60, available.Y - footerHeight - 8);
        if (ImGui.BeginTable("farmingShell", 2, ImGuiTableFlags.SizingStretchProp))
        {
            try
            {
                ImGui.TableSetupColumn("Navigation", ImGuiTableColumnFlags.WidthFixed, this.UseLcars ? 40 : 64);
                ImGui.TableSetupColumn("Page", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableNextRow(); ImGui.TableSetColumnIndex(0);
                ImGui.BeginChild("farmingRail", new Vector2(0, bodyHeight), false);
                try
                {
                    this.DrawDashboardRail();
                }
                finally { ImGui.EndChild(); }
                ImGui.TableSetColumnIndex(1);
                ImGui.BeginChild("farmingPage", new Vector2(0, bodyHeight), false, ImGuiWindowFlags.AlwaysUseWindowPadding);
                try
                {
                    if (this.farmingDashboardResetScroll) { ImGui.SetScrollY(0); this.farmingDashboardResetScroll = false; }
                    this.DrawFarmingDashboardHeading();
                    switch (this.farmingDashboardPage)
                    {
                        case "Grind": this.DrawFarmingDashboardGrind(selectedFate); break;
                        case "Settings": this.DrawFarmingDashboardSettings(); break;
                        case "History": this.DrawFarmingStatistics(); break;
                        case "Plugins": this.DrawFarmingDependencies(); break;
                        case "Console": this.DrawLiveLogsTab(compact: true); break;
                        case "Changelog":
                            ImGui.TextWrapped("1.0 - Unified workspace: a complete redesign of tracking, planning, progression, settings and diagnostics with the same Auto FATE design spec.\n\n0.2.11 - Auto FATE styling: charcoal surfaces, violet accents, rounded cards, icon rail, custom draggable header and hero run controls.\n\n0.2.10 - A farming-first display: sidebar navigation, compact goal and limit controls, searchable expansion-based zone selection, ordered route queue, live FATE cards and persistent run controls. Advanced options are on Settings; the original workspace remains available.");
                            ImGui.Spacing(); ImGui.Separator(); ImGui.Spacing();
                            ImGui.TextWrapped("0.2.9 - Prevent competing Auto FATE routes, skip ineligible levels before routing, and fix journal retention file locking.");
                            break;
                        default:
                            ImGui.TextWrapped("iFate by Shi. A FATE tracker and farming companion. This layout follows Auto FATE's farming workflow, implemented with iFate's own controls and services.");
                            ImGui.Spacing(); ImGui.TextWrapped("Choose a goal, select unlocked zones, set your limits and start. Pause or Stop is always available below. Use Full workspace for the existing progression and tracking views.");
                            break;
                    }
                    this.farmingDashboardDrawFrames++;
                    this.farmingDashboardLastDrawPage = this.farmingDashboardPage;
                }
                finally { ImGui.EndChild(); }
            }
            finally { ImGui.EndTable(); }
        }
        ImGui.Separator();
        this.DrawFarmingDashboardDock();
        this.farmingDashboardDockFits = ImGui.GetCursorScreenPos().Y <= ImGui.GetWindowPos().Y + ImGui.GetWindowSize().Y;
    }

    private void DrawFarmingDashboardHeading()
    {
        ImGui.TextColored(DashboardAccent, this.farmingDashboardPage.ToUpperInvariant());
        ImGui.SameLine();
        var runState = this.farmingRun is { IsPaused: true } ? "Paused" : this.farmingBreak.Active ? "On break" : this.farmingRun is not null ? "Running" : this.configuration.EnableContinuousFateAutomation ? "Continuous farming" : "Ready";
        ImGui.TextColored(this.farmingRun is { IsPaused: false } ? new(.43f, .83f, .61f, 1) : DashboardMuted, runState);
        var zone = this.clientState.IsLoggedIn ? this.GetZoneName(this.clientState.TerritoryType) : "Log in to plan your run";
        ImGui.TextColored(DashboardMuted, $"{zone}  /  Instance {this.clientState.Instance}");
        ImGui.Spacing(); ImGui.Separator(); ImGui.Spacing();
    }

    private void DrawFarmingDashboardGrind(FateViewModel? selectedFate)
    {
        var s = this.configuration.FarmingRun;
        this.DrawSessionDisplay();
        ImGui.TextUnformatted(this.farmingRun is null ? "What are we farming?" : "Your farming run");
        ImGui.BeginDisabled(this.farmingRun is not null);
        try
        {
            ImGui.SetNextItemWidth(-1);
            this.DrawFarmingAutomaticGoals(compact: true);
            if (ImGui.BeginTable("dashboardLimits", 3, ImGuiTableFlags.SizingStretchSame))
            {
                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(0); ImGui.TextColored(DashboardMuted, "FATE limit"); var fates = s.FateLimit; ImGui.SetNextItemWidth(-1);
                if (ImGui.InputInt("##dashboardFateLimit", ref fates)) { s.FateLimit = Math.Max(0, fates); this.configuration.Save(); }
                ImGui.TableSetColumnIndex(1); ImGui.TextColored(DashboardMuted, "Minutes"); var minutes = s.MinuteLimit; ImGui.SetNextItemWidth(-1);
                if (ImGui.InputInt("##dashboardMinuteLimit", ref minutes)) { s.MinuteLimit = Math.Max(0, minutes); this.configuration.Save(); }
                ImGui.TableSetColumnIndex(2); ImGui.TextColored(DashboardMuted, "Levels to gain"); var levels = s.LevelsToGain; ImGui.SetNextItemWidth(-1);
                if (ImGui.InputInt("##dashboardLevelLimit", ref levels)) { s.LevelsToGain = Math.Clamp(levels, 0, 100); this.configuration.Save(); }
                ImGui.EndTable();
            }
            ImGui.TextColored(DashboardMuted, "Zero means no limit.");
            if (s.AutomaticGoal.Length == 0)
            {
                var gems = (int)s.GemstoneBalanceTarget; ImGui.SetNextItemWidth(180);
                if (ImGui.InputInt("Gemstone goal", ref gems)) { s.GemstoneBalanceTarget = (uint)Math.Clamp(gems, 0, 1500); this.configuration.Save(); }
            }
            var finish = (int)s.FinishAction; ImGui.SetNextItemWidth(210);
            if (ImGui.Combo("After the run", ref finish, "Stay here\0Return home\0Request logout\0Return to inn\0Close game\0")) { s.FinishAction = (FarmingFinishAction)finish; this.configuration.Save(); }
        }
        finally { ImGui.EndDisabled(); }
        if (this.farmingRun is { } activeRun)
        {
            ImGui.Spacing();
            ImGui.TextColored(DashboardAccent, $"{activeRun.CompletedFates} FATEs completed  /  {activeRun.Elapsed(DateTime.UtcNow):hh\\:mm\\:ss} active");
            ImGui.TextColored(this.automationStage.Color, this.automationStage.Label);
            if (selectedFate is not null) ImGui.ProgressBar(selectedFate.ProgressRatio, new Vector2(-1, 14), selectedFate.Name);
        }
        var snapshot = this.GetHudOverlaySnapshot();
        snapshot = snapshot with { Entries = FateQuickView.Sort(this.quickEntries, this.configuration.HudFateSort, 100) };
        ImGui.Spacing();
        if (ImGui.GetContentRegionAvail().X >= 720 && ImGui.BeginTable("dashboardPlanning", 2, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("Zones", ImGuiTableColumnFlags.WidthStretch, 1.1f);
            ImGui.TableSetupColumn("Live", ImGuiTableColumnFlags.WidthStretch, 1);
            ImGui.TableNextRow(); ImGui.TableSetColumnIndex(0); this.DrawFarmingDashboardZones();
            ImGui.TableSetColumnIndex(1); this.DrawFarmingDashboardLive(snapshot, selectedFate);
            ImGui.EndTable();
        }
        else
        { this.DrawFarmingDashboardZones(); ImGui.Spacing(); this.DrawFarmingDashboardLive(snapshot, selectedFate); }
    }

    private void RefreshFarmingDashboardZones()
    {
        if (this.farmingDashboardZones.Count == 0)
            this.farmingDashboardZones = this.dataManager.GetExcelSheet<TerritoryType>()
                .Where(t => t.RowId != 0 && !t.IsPvpZone && t.TerritoryIntendedUse.RowId == 1 && t.ExVersion.RowId <= 5)
                .Select(t => new DashboardZone(t.RowId, t.PlaceName.Value.Name.ToString(), (int)t.ExVersion.RowId))
                .Where(t => t.Name.Length > 0).OrderBy(t => t.Expansion).ThenBy(t => t.Name).ToList();
        if (DateTime.UtcNow < this.farmingDashboardRefresh) return;
        this.farmingDashboardRefresh = DateTime.UtcNow.AddSeconds(2);
        this.farmingDashboardUnlocked.Clear();
        foreach (var aetheryte in this.aetheryteList.Where(a => !a.IsApartment && !a.IsSharedHouse && a.SubIndex == 0)) this.farmingDashboardUnlocked.Add(aetheryte.TerritoryId);
    }

    private void DrawFarmingDashboardZones()
    {
        var s = this.configuration.FarmingRun;
        ImGui.TextUnformatted("Choose your zones");
        var switchWhenEmpty = s.SwapZonesWhenEmpty;
        if (ResponsiveCheckbox("Switch to the next selected zone when no eligible FATEs remain", ref switchWhenEmpty))
        { s.SwapZonesWhenEmpty = switchWhenEmpty; this.configuration.Save(); }
        ImGui.TextWrapped($"Empty-zone wait: {s.EmptyZoneSeconds}s. Configure party, Twist of Fate and instance/world rotation in Run plan > Zone rotation.");
        ImGui.TextColored(DashboardMuted, $"{s.Zones.Count} selected  /  in visit order");
        ImGui.SetNextItemWidth(-1); ImGui.InputTextWithHint("##zoneSearch", "Search zones...", ref this.farmingDashboardSearch, 100);
        var expansion = this.farmingDashboardExpansion + 1; ImGui.SetNextItemWidth(-1);
        if (ImGui.Combo("##zoneExpansion", ref expansion, "All expansions\0A Realm Reborn\0Heavensward\0Stormblood\0Shadowbringers\0Endwalker\0Dawntrail\0")) this.farmingDashboardExpansion = expansion - 1;
        ImGui.Checkbox("Unlocked only", ref this.farmingDashboardUnlockedOnly);
        ImGui.BeginDisabled(this.farmingRun is not null);
        try
        {
            if (ImGui.SmallButton("Use current zone") && this.farmingDashboardZones.Any(z => z.Id == this.clientState.TerritoryType))
            { s.Zones.Clear(); s.Zones.Add(this.clientState.TerritoryType); this.configuration.Save(); }
            ImGui.SameLine(); if (ImGui.SmallButton("Clear")) { s.Zones.Clear(); this.configuration.Save(); }
            ImGui.BeginChild("zoneLibrary", new Vector2(0, 245), true);
            try
            {
                var shown = 0; var lastExpansion = -1;
                foreach (var zone in this.farmingDashboardZones)
                {
                    var unlocked = this.farmingDashboardUnlocked.Contains(zone.Id);
                    if (this.farmingDashboardUnlockedOnly && !unlocked || this.farmingDashboardExpansion >= 0 && this.farmingDashboardExpansion != zone.Expansion || !zone.Name.Contains(this.farmingDashboardSearch, StringComparison.OrdinalIgnoreCase)) continue;
                    if (lastExpansion != zone.Expansion) { lastExpansion = zone.Expansion; ImGui.Spacing(); ImGui.TextColored(DashboardAccent, DashboardExpansions[zone.Expansion]); }
                    var selected = s.Zones.Contains(zone.Id); var live = this.cachedAllFates.Count(f => f.TerritoryTypeRowId == zone.Id);
                    if (this.DrawDashboardZoneCard(zone, selected, unlocked, live, s.Zones.IndexOf(zone.Id)))
                    { if (!selected) s.Zones.Add(zone.Id); else s.Zones.Remove(zone.Id); this.configuration.Save(); }
                    shown++;
                }
                if (shown == 0) ImGui.TextWrapped("No zones match. Try another expansion or turn off Unlocked only.");
            }
            finally { ImGui.EndChild(); }
            if (s.Zones.Count == 0) ImGui.TextWrapped(s.AutomaticGoal.Length == 0 ? "No selection: stay in your current zone." : "No selection: the goal chooses from all unlocked drop zones.");
            else if (ImGui.CollapsingHeader("Visit order"))
            {
                for (var i = 0; i < s.Zones.Count; i++)
                {
                    ImGui.PushID(i); var zone = s.Zones[i]; ImGui.TextUnformatted($"{i + 1}. {this.GetZoneName(zone)}");
                    ImGui.SameLine(); ImGui.BeginDisabled(i == 0);
                    if (ImGui.SmallButton("Up")) { (s.Zones[i - 1], s.Zones[i]) = (s.Zones[i], s.Zones[i - 1]); this.configuration.Save(); }
                    ImGui.EndDisabled(); ImGui.SameLine();
                    if (ImGui.SmallButton("Remove")) { s.Zones.RemoveAt(i--); this.configuration.Save(); } ImGui.PopID();
                }
            }
        }
        finally { ImGui.EndDisabled(); }
    }

    private void DrawFarmingDashboardLive(HudOverlaySnapshot snapshot, FateViewModel? selectedFate)
    {
        ImGui.TextUnformatted("Live FATEs");
        ImGui.TextColored(DashboardMuted, $"{snapshot.TotalFates} in this zone");
        if (snapshot.Currency.Length > 0) ImGui.TextWrapped(snapshot.Currency);
        if (snapshot.ForlornNearby) ImGui.TextColored(new Vector4(.95f, .79f, .36f, 1), "Forlorn nearby");
        ImGui.BeginChild("dashboardLiveFates", new Vector2(0, 330), true);
        try
        {
            foreach (var fate in snapshot.Entries)
            {
                ImGui.PushID(fate.Key);
                ImGui.PushStyleColor(ImGuiCol.ChildBg, this.DashboardSurface);
                var title = $"Lv.{fate.Level}  {fate.Name}";
                var detail = $"{FateQuickView.Timer(fate.Waiting ? fate.WaitingSeconds : fate.SecondsRemaining, fate.Waiting)}  /  {fate.Distance:0}y  /  {fate.Objective}";
                var rows = fate.HasBonus ? new[] { "BONUS", title, detail } : new[] { title, detail };
                var cardHeight = DashboardCardHeight(ImGui.GetContentRegionAvail().X, rows) + ImGui.GetFrameHeightWithSpacing() + 7 + ImGui.GetStyle().ItemSpacing.Y;
                ImGui.BeginChild("fateCard", new Vector2(0, cardHeight), false, ImGuiWindowFlags.AlwaysUseWindowPadding);
                if (fate.HasBonus) ImGui.TextColored(new Vector4(.95f, .79f, .36f, 1), "BONUS");
                if (this.DashboardWrappedSelection("##fate", title, ImGui.GetContentRegionAvail().X, selectedFate?.Key == fate.Key)) this.ActivateQuickFate(fate.Key, false);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(fate.Name);
                DashboardWrappedText(DashboardMuted, detail);
                ImGui.ProgressBar(Math.Clamp(fate.Progress / 100f, 0, 1), new Vector2(-1, 7), "");
                if (ImGui.SmallButton("Route")) this.ActivateQuickFate(fate.Key, true);
                ImGui.SameLine(); ImGui.TextColored(DashboardMuted, $"{fate.Progress:0}%");
                this.RecordDashboardCardFit("FATE " + fate.Name);
                ImGui.EndChild(); ImGui.PopStyleColor(); ImGui.PopID();
            }
            if (snapshot.Entries.Count == 0) ImGui.TextWrapped("Waiting for FATEs to appear. You can plan your zones while you wait.");
        }
        finally { ImGui.EndChild(); }
        if (ImGui.CollapsingHeader("Skipped FATEs")) foreach (var skip in this.farmingSelectionSkips.Take(12)) ImGui.TextWrapped($"{skip.Key}: {skip.Value}");
    }

    private void DrawFarmingDashboardSettings()
    {
        if (ImGui.BeginTabBar("farmingSettingsTabs"))
        {
            if (ImGui.BeginTabItem("Plan")) { this.DrawFarmingRunSettings(showActions: false); ImGui.EndTabItem(); }
            if (ImGui.BeginTabItem("Combat")) { this.DrawCombatEngineSettings(); ImGui.EndTabItem(); }
            if (ImGui.BeginTabItem("Travel")) { this.DrawMovementSettings(); ImGui.EndTabItem(); }
            if (ImGui.BeginTabItem("Display")) { this.DrawFarmingAppearanceSettings(); this.DrawQuickViewSettings(); ImGui.EndTabItem(); }
            ImGui.EndTabBar();
        }
    }

    private static string DashboardFitText(string text, float width)
    {
        if (ImGui.CalcTextSize(text).X <= width) return text;
        var length = text.Length;
        while (length > 0 && ImGui.CalcTextSize(text[..length] + "...").X > width) length--;
        return text[..length] + "...";
    }

    private void DrawFarmingDashboardDock()
    {
        var external = this.GetExternalFarmingOwner();
        var status = this.FarmingDockStatus();
        DashboardWrappedText(DashboardMuted, status);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(status);
        var width = ImGui.GetContentRegionAvail().X;
        if (this.farmingRun is null)
        {
            var canStop = this.configuration.EnableContinuousFateAutomation || this.HasAnyActiveAutomationSession();
            var startWidth = canStop ? (width - 10) * .6f : width;
            if (this.DrawDashboardHero("##startRun", "START", $"{this.configuration.FarmingRun.Zones.Count} selected zones  /  begin your plan", FontAwesomeIcon.Play, this.DashboardAccent, startWidth, this.clientState.IsLoggedIn && external.Length == 0)) this.StartFarmingRun();
            if (canStop) { ImGui.SameLine(); if (this.DrawDashboardHero("##stopLegacy", "STOP", "Stop current automation", FontAwesomeIcon.Stop, new(.93f, .42f, .5f, 1), width - startWidth - 10)) this.StopEverythingFromUi(); }
        }
        else
        {
            var half = (width - 10) / 2;
            var paused = this.farmingRun.IsPaused;
            if (this.DrawDashboardHero("##pauseRun", paused ? "RESUME" : "PAUSE", $"{this.farmingRun.CompletedFates} FATEs  /  {this.farmingRun.Elapsed(DateTime.UtcNow):hh\\:mm\\:ss}", paused ? FontAwesomeIcon.Play : FontAwesomeIcon.Pause, paused ? new(.46f, .86f, .66f, 1) : new(.92f, .74f, .34f, 1), half))
            { if (paused) this.ResumeFarmingRun(); else this.PauseFarmingRun(); }
            ImGui.SameLine();
            if (this.DrawDashboardHero("##stopRun", this.farmingRun?.StopAfterCurrent == true ? "STOP NOW" : "STOP", "Ctrl+click: finish the current FATE", FontAwesomeIcon.Stop, new(.93f, .42f, .5f, 1), half))
            { if (ImGui.GetIO().KeyCtrl && this.farmingRun is { StopAfterCurrent: false } run) run.StopAfterCurrent = true; else this.FinishFarmingRun("Stopped by user", false); }
        }
    }
}

