using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using iFate.Services;
namespace iFate.Windows;
public sealed partial class MainWindow
{
    private void PushLcarsChrome()
    {
        void C(ImGuiCol slot, Vector4 value) { ImGui.PushStyleColor(slot, value); this.farmingStyleColors++; }
        void S(ImGuiStyleVar slot, float value) { ImGui.PushStyleVar(slot, value); this.farmingStyleVariables++; }
        void V(ImGuiStyleVar slot, Vector2 value) { ImGui.PushStyleVar(slot, value); this.farmingStyleVariables++; }
        var raised = new Vector4(.12f, .13f, .19f, 1); var hover = new Vector4(.22f, .20f, .31f, 1);
        C(ImGuiCol.WindowBg, LcarsPalette.Background); C(ImGuiCol.ChildBg, Vector4.Zero); C(ImGuiCol.PopupBg, raised);
        C(ImGuiCol.Text, LcarsPalette.Text); C(ImGuiCol.TextDisabled, LcarsPalette.Muted);
        C(ImGuiCol.Border, new(.27f, .27f, .38f, 1)); C(ImGuiCol.BorderShadow, Vector4.Zero);
        C(ImGuiCol.FrameBg, raised); C(ImGuiCol.FrameBgHovered, hover); C(ImGuiCol.FrameBgActive, new(.28f, .25f, .37f, 1));
        C(ImGuiCol.Button, raised); C(ImGuiCol.ButtonHovered, hover); C(ImGuiCol.ButtonActive, new(.34f, .27f, .19f, 1));
        C(ImGuiCol.Header, new(.16f, .14f, .23f, 1)); C(ImGuiCol.HeaderHovered, hover); C(ImGuiCol.HeaderActive, new(.29f, .23f, .36f, 1));
        C(ImGuiCol.CheckMark, LcarsPalette.Amber); C(ImGuiCol.SliderGrab, LcarsPalette.Lavender); C(ImGuiCol.SliderGrabActive, LcarsPalette.Amber);
        C(ImGuiCol.ScrollbarBg, LcarsPalette.Background); C(ImGuiCol.ScrollbarGrab, LcarsPalette.Blue); C(ImGuiCol.ScrollbarGrabHovered, LcarsPalette.Lavender); C(ImGuiCol.ScrollbarGrabActive, LcarsPalette.Amber);
        C(ImGuiCol.Separator, LcarsPalette.Lavender with { W = .45f }); C(ImGuiCol.TextSelectedBg, new(.25f, .22f, .38f, 1));
        C(ImGuiCol.Tab, raised); C(ImGuiCol.TabActive, new(.29f, .23f, .36f, 1)); C(ImGuiCol.TabHovered, hover);
        C(ImGuiCol.TitleBg, LcarsPalette.Background); C(ImGuiCol.TitleBgActive, raised);
        S(ImGuiStyleVar.Alpha, 1); S(ImGuiStyleVar.WindowRounding, 18); S(ImGuiStyleVar.WindowBorderSize, 0);
        V(ImGuiStyleVar.WindowPadding, new(8, 6)); S(ImGuiStyleVar.ChildRounding, 18); S(ImGuiStyleVar.ChildBorderSize, 0);
        S(ImGuiStyleVar.PopupRounding, 14); S(ImGuiStyleVar.FrameRounding, 16); S(ImGuiStyleVar.FrameBorderSize, 0);
        V(ImGuiStyleVar.FramePadding, new(7, 3)); V(ImGuiStyleVar.ItemSpacing, new(4, 3)); V(ImGuiStyleVar.ItemInnerSpacing, new(4, 3));
        S(ImGuiStyleVar.ScrollbarSize, 8); S(ImGuiStyleVar.ScrollbarRounding, 8); S(ImGuiStyleVar.GrabRounding, 12); S(ImGuiStyleVar.GrabMinSize, 14);
    }

    private void DrawLcarsHeader()
    {
        var origin = ImGui.GetCursorScreenPos(); var width = ImGui.GetContentRegionAvail().X; var draw = ImGui.GetWindowDrawList();
        var state = this.farmingRun is { IsPaused: true } ? "PAUSED" : this.occultAssistActive || this.farmingRun is not null || this.configuration.EnableContinuousFateAutomation ? "ACTIVE" : "STANDBY";
        var switchText = this.configuration.UseControlPanelMode || this.configuration.UseFarmingDashboard ? "Workspace" : "Farming";
        var switchWidth = Math.Max(110, ImGui.CalcTextSize(switchText).X + ImGui.GetStyle().FramePadding.X * 2);
        var buttonHeight = Math.Max(25, ImGui.GetFrameHeight()); var closeWidth = Math.Max(25, buttonHeight);
        var actionsWidth = switchWidth + closeWidth + 4;
        var stacked = 54 + ImGui.CalcTextSize("iFATE / " + state).X + actionsWidth > width;
        var actionY = stacked ? Math.Max(44, 26 + ImGui.GetTextLineHeight()) : 13;
        draw.AddRectFilled(origin, origin + new Vector2(width, 34), DashboardColor(LcarsPalette.Amber), 16);
        draw.AddRectFilled(origin + new Vector2(34, 9), origin + new Vector2(width + 2, 36), DashboardColor(LcarsPalette.Background), 12);
        draw.AddRectFilled(origin + new Vector2(0, 18), origin + new Vector2(34, 38), DashboardColor(LcarsPalette.Amber));
        draw.AddRectFilled(origin + new Vector2(width * .62f, 0), origin + new Vector2(width * .78f, 9), DashboardColor(LcarsPalette.Lavender));
        draw.AddRectFilled(origin + new Vector2(width * .78f + 4, 0), origin + new Vector2(width - 12, 9), DashboardColor(LcarsPalette.Blue));
        ImGui.InvisibleButton("##lcarsHeaderDrag", new Vector2(Math.Max(1, stacked ? width : width - actionsWidth), 38));
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);
        draw.AddText(origin + new Vector2(8, 19), DashboardColor(LcarsPalette.Ink), "01");
        draw.AddText(origin + new Vector2(46, 18), DashboardColor(LcarsPalette.Amber), "iFATE / " + state);
        ImGui.SetCursorScreenPos(origin + new Vector2(Math.Max(0, width - actionsWidth), actionY));
        if (ImGui.Button(switchText, new Vector2(switchWidth, buttonHeight)))
        { this.configuration.UseFarmingDashboard = !this.configuration.UseControlPanelMode && !this.configuration.UseFarmingDashboard; this.configuration.UseControlPanelMode = false; this.configuration.Save(); }
        ImGui.SameLine(0, 4); if (ImGui.Button("X##closeLcars", new Vector2(closeWidth, buttonHeight))) this.IsOpen = false;
        ImGui.SetCursorScreenPos(origin + new Vector2(0, Math.Max(44, actionY + buttonHeight + 6)));
    }

    private bool DrawLcarsNavigation(string name, FontAwesomeIcon icon, bool selected, bool narrow, int index)
    {
        var origin = ImGui.GetCursorScreenPos(); var width = narrow ? 32 : ImGui.GetContentRegionAvail().X;
        var height = Math.Max(24, (narrow ? ImGui.GetTextLineHeight() : DashboardTextHeight(name.ToUpperInvariant(), width - 47)) + 8);
        var clicked = ImGui.InvisibleButton("##lcarsNav" + name, new Vector2(Math.Max(1, width), height));
        var hover = ImGui.IsItemHovered(); var draw = ImGui.GetWindowDrawList();
        var color = selected ? LcarsPalette.Amber : LcarsPalette.Segment(index);
        if (hover) color = Vector4.Lerp(color, Vector4.One, .14f);
        draw.AddRectFilled(origin, origin + new Vector2(width, height), DashboardColor(color), height / 2f);
        if (!selected) draw.AddRectFilled(origin + new Vector2(11, 3), origin + new Vector2(width - 3, height - 3), DashboardColor(LcarsPalette.Background), (height - 6) / 2f);
        if (narrow) DashboardIcon(icon, origin + new Vector2(9, 5), selected ? LcarsPalette.Ink : color);
        else
        {
            var label = name.ToUpperInvariant();
            draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), origin + new Vector2(14, 4), DashboardColor(selected ? LcarsPalette.Ink : color), label, Math.Max(1, width - 47));
            draw.AddText(origin + new Vector2(width - 26, 4), DashboardColor(selected ? LcarsPalette.Ink : color), (index + 1).ToString("00"));
        }
        if (hover) ImGui.SetTooltip(name);
        return clicked;
    }

    private void DrawLcarsSection(string label)
    {
        var origin = ImGui.GetCursorScreenPos(); var width = ImGui.GetContentRegionAvail().X; var draw = ImGui.GetWindowDrawList();
        var text = label.ToUpperInvariant(); var textWidth = Math.Min(width, ImGui.CalcTextSize(text).X + 16);
        var height = DashboardTextHeight(text, Math.Max(1, width - 16)) + 6;
        draw.AddRectFilled(origin, origin + new Vector2(Math.Max(1, textWidth), height), DashboardColor(LcarsPalette.Lavender), 12);
        draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), origin + new Vector2(8, 3), DashboardColor(LcarsPalette.Ink), text, Math.Max(1, width - 16));
        if (width > textWidth + 12) draw.AddRectFilled(origin + new Vector2(textWidth + 6, 0), origin + new Vector2(width, height), DashboardColor(LcarsPalette.Blue), 12);
        ImGui.Dummy(new Vector2(width, height + 3));
    }
}
