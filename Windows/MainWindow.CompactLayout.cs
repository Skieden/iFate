using System.Numerics;
using Dalamud.Bindings.ImGui;
namespace iFate.Windows;
public sealed partial class MainWindow
{
    private readonly List<string> compactLayoutOverflows = [];
    private void RecordDashboardCardFit(string name)
    {
        var bottom = ImGui.GetWindowPos().Y + ImGui.GetWindowSize().Y - ImGui.GetStyle().WindowPadding.Y;
        var contentBottom = ImGui.GetCursorScreenPos().Y - ImGui.GetStyle().ItemSpacing.Y;
        if (contentBottom > bottom + 2) this.compactLayoutOverflows.Add($"{name}: {contentBottom - bottom:0.0}px vertical overflow");
    }
    private static float DashboardTextHeight(string text, float width)
        => Math.Max(ImGui.GetTextLineHeight(), ImGui.CalcTextSize(text, false, Math.Max(1, width)).Y);
    private static float DashboardCardHeight(float width, params string[] rows)
    {
        var padding = ImGui.GetStyle().WindowPadding;
        return padding.Y * 2 + rows.Sum(row => DashboardTextHeight(row, width - padding.X * 2))
            + Math.Max(0, rows.Length - 1) * ImGui.GetStyle().ItemSpacing.Y;
    }
    private static void DashboardWrappedText(Vector4 color, string text)
    {
        ImGui.PushTextWrapPos(0);
        try { ImGui.TextColored(color, text); }
        finally { ImGui.PopTextWrapPos(); }
    }
    private bool DashboardWrappedSelection(string id, string text, float width, bool selected = false)
    {
        var origin = ImGui.GetCursorScreenPos(); var height = DashboardTextHeight(text, width);
        var clicked = ImGui.InvisibleButton(id, new Vector2(Math.Max(1, width), height));
        var draw = ImGui.GetWindowDrawList();
        if (selected || ImGui.IsItemHovered()) draw.AddRectFilled(origin, origin + new Vector2(width, height), DashboardColor(this.DashboardSurface), 3);
        draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), origin, DashboardColor(this.DashboardText), text, Math.Max(1, width));
        return clicked;
    }
    private float DashboardHeroHeight(string title, string subtitle, float width)
        => 12 + DashboardTextHeight(title, width - (this.UseLcars ? 48 : 56))
            + (subtitle.Length == 0 ? 0 : 3 + DashboardTextHeight(subtitle, width - (this.UseLcars ? 48 : 56)));
    private string FarmingDockStatus()
    {
        var external = this.GetExternalFarmingOwner();
        return external.Length > 0 ? $"{external} is running; stop that run before starting iFate." : this.farmingRun is not null ? this.farmingRunStatus : this.configuration.EnableContinuousFateAutomation ? "Continuous farming is active." : "Choose a goal and zones, then start when ready.";
    }
    private float FarmingDockHeight(float width)
    {
        float ButtonHeight(string title, string subtitle, float buttonWidth) => Math.Max(54, this.DashboardHeroHeight(title, subtitle, buttonWidth));
        float height;
        if (this.farmingRun is null)
        {
            var canStop = this.configuration.EnableContinuousFateAutomation || this.HasAnyActiveAutomationSession();
            var startWidth = canStop ? (width - 10) * .6f : width;
            height = ButtonHeight("START", $"{this.configuration.FarmingRun.Zones.Count} selected zones  /  begin your plan", startWidth);
            if (canStop) height = Math.Max(height, ButtonHeight("STOP", "Stop current automation", width - startWidth - 10));
        }
        else
        {
            var half = (width - 10) / 2;
            height = Math.Max(ButtonHeight(this.farmingRun.IsPaused ? "RESUME" : "PAUSE", $"{this.farmingRun.CompletedFates} FATEs  /  {this.farmingRun.Elapsed(DateTime.UtcNow):hh\\:mm\\:ss}", half),
                ButtonHeight(this.farmingRun.StopAfterCurrent ? "STOP NOW" : "STOP", "Ctrl+click: finish the current FATE", half));
        }
        return DashboardTextHeight(this.FarmingDockStatus(), width) + height + ImGui.GetStyle().ItemSpacing.Y * 2 + 8;
    }
}
