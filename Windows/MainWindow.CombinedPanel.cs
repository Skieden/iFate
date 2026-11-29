using System.Numerics;
using Dalamud.Bindings.ImGui;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private long controlPanelDrawFrames;
    private bool controlPanelDockFits;
    private Vector2 controlPanelWindowSize;

    private void DrawControlPanel(FateViewModel? selectedFate)
    {
        this.UpdateAutomationStageSnapshot();
        this.controlPanelWindowSize = ImGui.GetWindowSize();
        this.DrawDashboardChromeHeader();
        var available = ImGui.GetContentRegionAvail();
        var height = iFate.Services.ResponsiveLayout.BodyHeight(available.Y, this.FarmingDockHeight(available.X));
        ImGui.BeginChild("compactControlBody", new Vector2(0, height), false, ImGuiWindowFlags.AlwaysUseWindowPadding);
        try
        {
            var snapshot = this.GetHudOverlaySnapshot();
            if (this.UseLcars) this.DrawLcarsSection("Operations control");
            else ImGui.TextColored(this.DashboardAccent, "CONTROL PANEL");
            ImGui.TextColored(this.DashboardMuted, $"{this.GetZoneName(this.clientState.TerritoryType)}  /  Instance {this.clientState.Instance}  /  {snapshot.TotalFates} live FATEs");
            this.DrawSessionDisplay();
            ImGui.TextColored(this.automationStage.Color, this.automationStage.Label);
            if (!string.IsNullOrWhiteSpace(this.routeActionStatus)) ImGui.TextWrapped(this.routeActionStatus);
            if (snapshot.ForlornNearby) ImGui.TextColored(new Vector4(.92f, .74f, .34f, 1), "FORLORN NEARBY");
            if (selectedFate is { } focus)
            {
                ImGui.TextWrapped(focus.Name);
                ImGui.ProgressBar(focus.ProgressRatio, new Vector2(-1, 8), "");
            }
            ImGui.Spacing(); ImGui.Separator(); ImGui.Spacing();
            ImGui.TextUnformatted("Live FATEs");
            var sort = (int)this.configuration.HudFateSort; ImGui.SetNextItemWidth(-1);
            if (ImGui.Combo("##compactSort", ref sort, "Recommended\0Bonus then time\0Time remaining\0Progress\0Distance\0Level\0")) { this.configuration.HudFateSort = (FateQuickSort)sort; this.configuration.Save(); }
            this.DrawCompactFateCards(snapshot);
            if (ImGui.CollapsingHeader("Tracker actions")) this.DrawControlPanelPrimaryActions(selectedFate, this.GetPendingReadyCompletionCount());
            if (ImGui.CollapsingHeader("Farming run plan")) this.DrawFarmingRunSettings(showActions: false);
            if (ImGui.CollapsingHeader("Goals and progression")) this.DrawControlPanelProgressSummary(selectedFate, this.clientState.TerritoryType);
            if (ImGui.CollapsingHeader("Combat and automation"))
            {
                var adapt = this.configuration.EnableJobAwareCombatPlanning;
                if (ImGui.Checkbox("Adapt combat to job and scenario", ref adapt)) { this.configuration.EnableJobAwareCombatPlanning = adapt; this.configuration.Save(); }
                var dodge = this.configuration.DodgeAreaAttacksWhileHolding;
                if (ImGui.Checkbox("Dodge area attacks while holding", ref dodge)) { this.configuration.DodgeAreaAttacksWhileHolding = dodge; this.configuration.Save(); }
                this.DrawJobCombatPlan();
                this.DrawCombatEngineSettings();
                this.DrawControlPanelTopToggles();
                var continuous = this.configuration.EnableContinuousFateAutomation;
                if (ImGui.Checkbox("Continuous farming", ref continuous)) this.SetContinuousFateAutomationEnabled(continuous, "Control panel");
            }
            if (ImGui.CollapsingHeader("Display and wallet")) { this.DrawFarmingAppearanceSettings(); this.DrawQuickViewSettings(); this.DrawGilSession(); }
            if (ImGui.CollapsingHeader("Chocobo Companion")) this.DrawChocoboCompanionSettings();
            this.controlPanelDrawFrames++;
        }
        finally { ImGui.EndChild(); }
        ImGui.Separator(); this.DrawFarmingDashboardDock();
        this.controlPanelDockFits = ImGui.GetCursorScreenPos().Y <= ImGui.GetWindowPos().Y + ImGui.GetWindowSize().Y;
    }

    private void DrawCompactFateCards(HudOverlaySnapshot snapshot)
    {
        foreach (var fate in snapshot.Entries)
        {
            ImGui.PushID(fate.Key); ImGui.PushStyleColor(ImGuiCol.ChildBg, this.DashboardSurface);
            var title = $"Lv.{fate.Level} {fate.Name}";
            var detail = $"{FateQuickView.Timer(fate.Waiting ? fate.WaitingSeconds : fate.SecondsRemaining, fate.Waiting)} / {fate.Progress:0}% / {fate.Distance:0}y / {fate.Objective}" + (fate.HasBonus ? " / BONUS" : "");
            var innerWidth = Math.Max(1, ImGui.GetContentRegionAvail().X - ImGui.GetStyle().WindowPadding.X * 2);
            var cardHeight = ImGui.GetStyle().WindowPadding.Y * 2 + Math.Max(ImGui.GetFrameHeight(), DashboardTextHeight(title, innerWidth - 40)) + DashboardTextHeight(detail, innerWidth) + 6 + ImGui.GetStyle().ItemSpacing.Y * 2;
            ImGui.BeginChild("compactFateCard", new Vector2(0, cardHeight), false, ImGuiWindowFlags.AlwaysUseWindowPadding);
            try
            {
                var available = ImGui.GetContentRegionAvail().X;
                if (this.DashboardWrappedSelection("##track", title, Math.Max(1, available - 40))) this.ActivateQuickFate(fate.Key, false);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(fate.Name);
                ImGui.SameLine();
                if (ImGui.SmallButton("Go")) this.ActivateQuickFate(fate.Key, true);
                DashboardWrappedText(fate.HasBonus ? new Vector4(.92f, .74f, .34f, 1) : this.DashboardMuted, detail);
                ImGui.ProgressBar(Math.Clamp(fate.Progress / 100f, 0, 1), new Vector2(-1, 6), "");
            }
            finally { this.RecordDashboardCardFit("compact FATE " + fate.Name); ImGui.EndChild(); ImGui.PopStyleColor(); ImGui.PopID(); }
        }
        if (snapshot.Entries.Count == 0) ImGui.TextColored(this.DashboardMuted, "Waiting for a live FATE.");
    }
}
