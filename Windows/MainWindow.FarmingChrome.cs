using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private bool UseLcars => this.configuration.FarmingRun.LcarsInterface;
    private Vector4 DashboardSurface => this.UseLcars ? LcarsPalette.Surface : this.configuration.FarmingRun.LightTheme ? new(.90f, .91f, .94f, 1) : new(.082f, .09f, .118f, 1);
    private Vector4 DashboardText => this.UseLcars ? LcarsPalette.Text : this.configuration.FarmingRun.LightTheme ? new(.10f, .11f, .16f, 1) : new(.965f, .965f, .975f, 1);

    private void PushDashboardChrome()
    {
        if (this.UseLcars) { this.PushLcarsChrome(); return; }
        var light = this.configuration.FarmingRun.LightTheme;
        var background = light ? new Vector4(.95f, .95f, .97f, .985f) : new(.05f, .054f, .076f, .985f);
        var raised = light ? new Vector4(.84f, .86f, .91f, 1) : new(.108f, .118f, .152f, 1);
        var hover = light ? new Vector4(.78f, .80f, .88f, 1) : new(.142f, .155f, .196f, 1);
        void Color(ImGuiCol slot, Vector4 value) { ImGui.PushStyleColor(slot, value); this.farmingStyleColors++; }
        void Scalar(ImGuiStyleVar slot, float value) { ImGui.PushStyleVar(slot, value); this.farmingStyleVariables++; }
        void Vector(ImGuiStyleVar slot, Vector2 value) { ImGui.PushStyleVar(slot, value); this.farmingStyleVariables++; }
        Color(ImGuiCol.WindowBg, background); Color(ImGuiCol.ChildBg, Vector4.Zero); Color(ImGuiCol.PopupBg, raised);
        Color(ImGuiCol.Text, this.DashboardText); Color(ImGuiCol.TextDisabled, this.DashboardMuted);
        Color(ImGuiCol.Border, new Vector4(1, 1, 1, light ? .18f : .09f)); Color(ImGuiCol.BorderShadow, Vector4.Zero);
        Color(ImGuiCol.FrameBg, light ? new(.82f, .84f, .90f, 1) : new(.16f, .175f, .22f, 1));
        Color(ImGuiCol.FrameBgHovered, hover); Color(ImGuiCol.FrameBgActive, hover + new Vector4(.025f, .025f, .025f, 0));
        Color(ImGuiCol.Button, raised); Color(ImGuiCol.ButtonHovered, hover); Color(ImGuiCol.ButtonActive, Vector4.Lerp(hover, this.DashboardAccent, .35f));
        Color(ImGuiCol.Header, Vector4.Lerp(raised, this.DashboardAccent, .25f)); Color(ImGuiCol.HeaderHovered, hover); Color(ImGuiCol.HeaderActive, Vector4.Lerp(hover, this.DashboardAccent, .4f));
        Color(ImGuiCol.CheckMark, this.DashboardAccent); Color(ImGuiCol.SliderGrab, this.DashboardAccent); Color(ImGuiCol.SliderGrabActive, Vector4.Lerp(this.DashboardAccent, Vector4.One, .2f));
        Color(ImGuiCol.ScrollbarBg, Vector4.Zero); Color(ImGuiCol.ScrollbarGrab, new(.56f, .59f, .64f, .28f));
        Color(ImGuiCol.ScrollbarGrabHovered, new(.56f, .59f, .64f, .55f)); Color(ImGuiCol.ScrollbarGrabActive, this.DashboardAccent);
        Color(ImGuiCol.Separator, new(1, 1, 1, light ? .16f : .055f)); Color(ImGuiCol.TextSelectedBg, this.DashboardAccent with { W = .35f });
        Color(ImGuiCol.Tab, this.DashboardSurface); Color(ImGuiCol.TabActive, Vector4.Lerp(raised, this.DashboardAccent, .3f)); Color(ImGuiCol.TabHovered, hover);
        Scalar(ImGuiStyleVar.Alpha, 1f);
        Scalar(ImGuiStyleVar.WindowRounding, 14); Scalar(ImGuiStyleVar.WindowBorderSize, 1); Vector(ImGuiStyleVar.WindowPadding, new(14, 12));
        Scalar(ImGuiStyleVar.ChildRounding, 12); Scalar(ImGuiStyleVar.ChildBorderSize, 0);
        Scalar(ImGuiStyleVar.PopupRounding, 10); Scalar(ImGuiStyleVar.FrameRounding, 7); Scalar(ImGuiStyleVar.FrameBorderSize, 0);
        Vector(ImGuiStyleVar.FramePadding, new(10, 6)); Vector(ImGuiStyleVar.ItemSpacing, new(10, 8)); Vector(ImGuiStyleVar.ItemInnerSpacing, new(6, 4));
        Scalar(ImGuiStyleVar.ScrollbarSize, 9); Scalar(ImGuiStyleVar.ScrollbarRounding, 9); Scalar(ImGuiStyleVar.GrabRounding, 6); Scalar(ImGuiStyleVar.GrabMinSize, 12);
    }

    private static uint DashboardColor(Vector4 color)
        => ImGui.ColorConvertFloat4ToU32(color with { W = color.W * ImGui.GetStyle().Alpha });

    private static void DashboardIcon(FontAwesomeIcon icon, Vector2 position, Vector4 color)
    {
        ImGui.PushFont(UiBuilder.IconFont);
        try { ImGui.GetWindowDrawList().AddText(position, DashboardColor(color), char.ConvertFromUtf32((int)icon)); }
        finally { ImGui.PopFont(); }
    }

    private void DrawDashboardChromeHeader()
    {
        if (this.UseLcars) { this.DrawLcarsHeader(); return; }
        var origin = ImGui.GetCursorScreenPos(); var width = ImGui.GetContentRegionAvail().X; var draw = ImGui.GetWindowDrawList();
        var switchText = this.configuration.UseControlPanelMode || this.configuration.UseFarmingDashboard ? "Workspace" : "Farming";
        var switchWidth = Math.Max(110, ImGui.CalcTextSize(switchText).X + ImGui.GetStyle().FramePadding.X * 2);
        var buttonHeight = Math.Max(30, ImGui.GetFrameHeight()); var closeWidth = Math.Max(30, buttonHeight);
        var state = this.farmingRun is { IsPaused: true } ? "PAUSED" : this.farmingRun is not null || this.configuration.EnableContinuousFateAutomation ? "RUNNING" : "READY";
        var pillWidth = ImGui.CalcTextSize(state).X + 24;
        var pillX = 52 + ImGui.CalcTextSize("iFate").X * 1.15f + 14;
        var actionsWidth = switchWidth + closeWidth + 6;
        var stacked = pillX + pillWidth + actionsWidth + 12 > width;
        var topHeight = Math.Max(48, buttonHeight + 18); var totalHeight = topHeight + (stacked ? buttonHeight + 8 : 0);
        draw.AddRectFilled(origin, origin + new Vector2(width, totalHeight), DashboardColor(this.DashboardSurface with { W = .65f }), 10);
        ImGui.InvisibleButton("##dashboardHeaderDrag", new Vector2(Math.Max(1, stacked ? width : width - actionsWidth), topHeight));
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);
        var badge = origin + new Vector2(12, 10);
        draw.AddRectFilled(badge, badge + new Vector2(28), DashboardColor(this.DashboardAccent with { W = .22f }), 7);
        DashboardIcon(FontAwesomeIcon.Bolt, badge + new Vector2(8, 5), this.DashboardAccent);
        draw.AddText(ImGui.GetFont(), ImGui.GetFontSize() * 1.15f, origin + new Vector2(52, 13), DashboardColor(this.DashboardText), "iFate");
        var stateColor = state == "PAUSED" ? new Vector4(.92f, .74f, .34f, 1) : new(.46f, .86f, .66f, 1);
        var pill = origin + new Vector2(pillX, 12);
        draw.AddRectFilled(pill, pill + new Vector2(pillWidth, Math.Max(24, ImGui.GetTextLineHeight() + 8)), DashboardColor(stateColor with { W = .12f }), 12);
        draw.AddText(pill + new Vector2(12, 4), DashboardColor(stateColor), state);
        ImGui.SetCursorScreenPos(origin + new Vector2(Math.Max(0, width - actionsWidth), stacked ? topHeight + 2 : 9));
        if (ImGui.Button(switchText, new Vector2(switchWidth, buttonHeight))) { this.configuration.UseFarmingDashboard = !this.configuration.UseControlPanelMode && !this.configuration.UseFarmingDashboard; this.configuration.UseControlPanelMode = false; this.configuration.Save(); }
        ImGui.SameLine(0, 6);
        if (ImGui.Button("X##closeFarming", new Vector2(closeWidth, buttonHeight))) this.IsOpen = false;
        ImGui.SetCursorScreenPos(origin + new Vector2(0, totalHeight + 8));
    }

    private void DrawDashboardRail()
    {
        var pages = new (string Name, FontAwesomeIcon Icon)[] { ("Grind", FontAwesomeIcon.Play), ("Settings", FontAwesomeIcon.SlidersH), ("History", FontAwesomeIcon.ChartLine), ("Plugins", FontAwesomeIcon.Plug), ("Console", FontAwesomeIcon.Terminal), ("Changelog", FontAwesomeIcon.Newspaper), ("About", FontAwesomeIcon.InfoCircle) };
        var pageNumber = 0;
        foreach (var page in pages)
        {
            if (this.UseLcars)
            {
                if (this.DrawLcarsNavigation(page.Name, page.Icon, this.farmingDashboardPage == page.Name, true, pageNumber++)) this.ShowFarmingDashboardPage(page.Name);
                continue;
            }
            var origin = ImGui.GetCursorScreenPos() + new Vector2(6, 0); var active = this.farmingDashboardPage == page.Name;
            ImGui.SetCursorScreenPos(origin);
            var clicked = ImGui.InvisibleButton("##rail" + page.Name, new Vector2(42)); var hovered = ImGui.IsItemHovered(); var draw = ImGui.GetWindowDrawList();
            if (active || hovered)
            {
                if (active) draw.AddRectFilled(origin - new Vector2(2), origin + new Vector2(44), DashboardColor(this.DashboardAccent with { W = .065f }), 14);
                draw.AddRectFilled(origin, origin + new Vector2(42), DashboardColor(active ? Vector4.Lerp(this.DashboardSurface, this.DashboardAccent, .25f) : this.DashboardSurface), 12);
                if (active) { draw.AddRect(origin, origin + new Vector2(42), DashboardColor(this.DashboardAccent with { W = .38f }), 12); draw.AddRectFilled(origin + new Vector2(-7, 10), origin + new Vector2(-4, 32), DashboardColor(this.DashboardAccent), 2); }
            }
            DashboardIcon(page.Icon, origin + new Vector2(13, 12), active ? this.DashboardText : this.DashboardMuted);
            if (hovered) ImGui.SetTooltip(page.Name);
            if (clicked) this.ShowFarmingDashboardPage(page.Name);
        }
    }

    private bool DrawDashboardHero(string id, string title, string subtitle, FontAwesomeIcon icon, Vector4 accent, float width, bool enabled = true)
    {
        var origin = ImGui.GetCursorScreenPos(); var draw = ImGui.GetWindowDrawList(); var size = new Vector2(Math.Max(1, width), Math.Max(54, this.DashboardHeroHeight(title, subtitle, width)));
        ImGui.BeginDisabled(!enabled); var clicked = ImGui.InvisibleButton(id, size); var hovered = ImGui.IsItemHovered(); ImGui.EndDisabled();
        if (this.UseLcars)
        {
            var color = enabled ? accent : LcarsPalette.Muted;
            draw.AddRectFilled(origin, origin + size, DashboardColor(Vector4.Lerp(LcarsPalette.Surface, color, hovered ? .25f : .08f)), 14);
            draw.AddRectFilled(origin, origin + new Vector2(28, size.Y), DashboardColor(color), 14);
            draw.AddRectFilled(origin + new Vector2(14, 0), origin + new Vector2(28, size.Y), DashboardColor(color));
            DashboardIcon(icon, origin + new Vector2(8, (size.Y - ImGui.GetTextLineHeight()) / 2), LcarsPalette.Ink);
            var contentWidth = Math.Max(1, width - 48);
            draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), origin + new Vector2(38, 6), DashboardColor(enabled ? LcarsPalette.Text : LcarsPalette.Muted), title, contentWidth);
            if (subtitle.Length > 0) draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), origin + new Vector2(38, 9 + DashboardTextHeight(title, contentWidth)), DashboardColor(LcarsPalette.Muted), subtitle, contentWidth);
            return clicked;
        }
        var alpha = enabled ? 1f : .4f;
        draw.AddRectFilled(origin, origin + size, DashboardColor(Vector4.Lerp(this.DashboardSurface, accent, hovered ? .30f : .19f) with { W = alpha }), 12);
        draw.AddRect(origin, origin + size, DashboardColor(accent with { W = (hovered ? .65f : .35f) * alpha }), 12);
        draw.AddLine(origin + new Vector2(14, 1), origin + new Vector2(width - 14, 1), DashboardColor(accent with { W = .25f * alpha }));
        DashboardIcon(icon, origin + new Vector2(17, 19), accent with { W = alpha });
        var textWidth = Math.Max(1, width - 56);
        draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), origin + new Vector2(44, 6), DashboardColor(this.DashboardText with { W = alpha }), title, textWidth);
        if (subtitle.Length > 0) draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), origin + new Vector2(44, 9 + DashboardTextHeight(title, textWidth)),
            DashboardColor(this.DashboardMuted with { W = alpha }), subtitle, textWidth);
        return clicked;
    }

    private bool DrawDashboardZoneCard(DashboardZone zone, bool selected, bool unlocked, int live, int visit)
    {
        var origin = ImGui.GetCursorScreenPos(); var width = ImGui.GetContentRegionAvail().X; var draw = ImGui.GetWindowDrawList();
        var detail = (selected ? $"#{visit + 1} in your route" : unlocked ? "Available" : "Aetheryte locked") + (live > 0 ? $" / {live} live FATEs" : "");
        var textWidth = Math.Max(1, width - 36);
        var nameHeight = DashboardTextHeight(zone.Name, textWidth);
        var height = nameHeight + DashboardTextHeight(detail, textWidth) + 12;
        ImGui.BeginDisabled(!unlocked && !selected); var clicked = ImGui.InvisibleButton($"##zoneCard{zone.Id}", new Vector2(width, height)); var hover = ImGui.IsItemHovered(); ImGui.EndDisabled();
        draw.AddRectFilled(origin, origin + new Vector2(width, height), DashboardColor(selected ? Vector4.Lerp(this.DashboardSurface, this.DashboardAccent, .13f) : this.DashboardSurface), 8);
        draw.AddRect(origin, origin + new Vector2(width, height), DashboardColor(selected ? this.DashboardAccent with { W = .4f } : new Vector4(1, 1, 1, hover ? .18f : .055f)), 8);
        var box = origin + new Vector2(7, 8);
        draw.AddRectFilled(box, box + new Vector2(13), DashboardColor(selected ? this.DashboardAccent : this.DashboardMuted with { W = .18f }), 3);
        if (selected) { draw.AddLine(box + new Vector2(2, 6), box + new Vector2(5, 9), DashboardColor(Vector4.One), 1.5f); draw.AddLine(box + new Vector2(5, 9), box + new Vector2(10, 3), DashboardColor(Vector4.One), 1.5f); }
        draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), origin + new Vector2(27, 5), DashboardColor(unlocked ? this.DashboardText : this.DashboardMuted), zone.Name, textWidth);
        draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), origin + new Vector2(27, 8 + nameHeight), DashboardColor(this.DashboardMuted), detail, textWidth);
        return clicked;
    }
}
