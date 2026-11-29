using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private int farmingStyleColors;
    private int farmingStyleVariables;

    public override void PreDraw()
    {
        this.WindowName = this.clientState.IsLoggedIn
            ? $"iFate - {this.GetZoneName(this.clientState.TerritoryType)}###iFateMainWindow"
            : "iFate###iFateMainWindow";
        this.Flags = ImGuiWindowFlags.None; // Keep a vertical fallback when a short window cannot hold its header and action dock.
        this.PushFarmingAppearance();
        this.PushIdleTransparency();
    }
    public override void PostDraw() { this.PopIdleTransparency(); this.PopFarmingAppearance(); }

    private void DragFarmingWindow()
    {
        if (this.configuration.FarmingRun.DragWindowAnywhere && ImGui.IsWindowHovered() && !ImGui.IsAnyItemActive() && !ImGui.IsAnyItemHovered() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);
    }

    private void PushFarmingAppearance()
    {
        if (this.UseLcars || this.UseUnifiedWorkspaceChrome) { this.PushDashboardChrome(); return; }
        var s = this.configuration.FarmingRun;
        if (s.Theme == "Default" && !s.LightTheme && !this.configuration.UseFarmingDashboard) return;
        var light = s.LightTheme;
        var accent = s.Theme switch { "Emerald" => new Vector4(.18f, .65f, .4f, 1), "Violet" => new Vector4(.58f, .35f, .85f, 1), "Default" when this.configuration.UseFarmingDashboard => new Vector4(.55f, .40f, .82f, 1), "Crimson" => new Vector4(.8f, .22f, .28f, 1), _ => new Vector4(.22f, .5f, .8f, 1) };
        void Push(ImGuiCol color, Vector4 value) { ImGui.PushStyleColor(color, value); this.farmingStyleColors++; }
        Push(ImGuiCol.WindowBg, light ? new(.94f, .94f, .96f, 1) : new(.075f, .08f, .1f, 1));
        Push(ImGuiCol.Text, light ? new(.1f, .1f, .13f, 1) : new(.94f, .94f, .97f, 1));
        Push(ImGuiCol.ChildBg, light ? new(.90f, .91f, .94f, 1) : new(.095f, .10f, .135f, 1));
        Push(ImGuiCol.Border, light ? new(.74f, .75f, .80f, .5f) : new(.27f, .28f, .36f, .5f));
        Push(ImGuiCol.FrameBg, light ? new(.8f, .82f, .85f, 1) : new(.15f, .16f, .2f, 1));
        Push(ImGuiCol.Header, accent * new Vector4(1, 1, 1, .55f));
        Push(ImGuiCol.HeaderHovered, accent * new Vector4(1, 1, 1, .8f));
        Push(ImGuiCol.HeaderActive, accent);
        Push(ImGuiCol.Button, accent * new Vector4(1, 1, 1, .65f));
        Push(ImGuiCol.ButtonHovered, accent);
        Push(ImGuiCol.CheckMark, accent);
        Push(ImGuiCol.SliderGrab, accent);
        if (this.configuration.UseFarmingDashboard)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 6f);
            ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 8f);
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(10, 8));
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(10, 6));
            this.farmingStyleVariables += 4;
        }
    }

    private void PopFarmingAppearance()
    { if (this.farmingStyleVariables > 0) ImGui.PopStyleVar(this.farmingStyleVariables); this.farmingStyleVariables = 0; if (this.farmingStyleColors > 0) ImGui.PopStyleColor(this.farmingStyleColors); this.farmingStyleColors = 0; }

    private string FormatFarmingFateName(FateViewModel fate)
        => (this.configuration.FarmingRun.FateNameFormat ?? "{Name}").Replace("{Level}", fate.MinLevel.ToString()).Replace("{Name}", fate.Name).Replace("{Zone}", fate.ZoneName);

    private void DrawFarmingAppearanceSettings()
    {
        this.DrawFarmingLanguageSetting();
        var s = this.configuration.FarmingRun; var changed = false;
        var show = s.ShowOnLogin; if (ImGui.Checkbox(this.FarmingLabel("Show iFate on login"), ref show)) { s.ShowOnLogin = show; changed = true; }
        var drag = s.DragWindowAnywhere; if (ImGui.Checkbox(this.FarmingLabel("Drag from empty window areas"), ref drag)) { s.DragWindowAnywhere = drag; changed = true; }
        var lcars = s.LcarsInterface; if (ImGui.Checkbox("LCARS interface", ref lcars)) { s.LcarsInterface = lcars; changed = true; }
        ImGui.BeginDisabled(s.LcarsInterface);
        var light = s.LightTheme; if (ImGui.Checkbox(this.FarmingLabel("Light appearance"), ref light)) { s.LightTheme = light; changed = true; }
        var themes = new[] { "Default", "Azure", "Emerald", "Violet", "Crimson" };
        var theme = Math.Max(0, Array.IndexOf(themes, s.Theme));
        if (ImGui.Combo(this.FarmingLabel("Colour theme"), ref theme, this.FarmingChoices("Default\0Azure\0Emerald\0Violet\0Crimson\0"))) { s.Theme = themes[theme]; changed = true; }
        ImGui.EndDisabled();
        var format = s.FateNameFormat; if (ImGui.InputText(this.FarmingLabel("Focused FATE name ({Level}, {Name}, {Zone})"), ref format, 200)) { s.FateNameFormat = format; changed = true; }
        if (changed) this.configuration.Save();
    }
}
