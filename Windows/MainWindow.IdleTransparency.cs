using Dalamud.Bindings.ImGui;
using System.Numerics;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private Vector2 opacityWindowPosition;
    private Vector2 opacityWindowSize;
    private bool opacityHasBounds;
    private DateTime opacityLastInteraction;

    private void PushIdleTransparency()
    {
        // Draw() is skipped while collapsed, so read the existing window before Begin().
        var window = ImGuiP.FindWindowByName(this.WindowName);
        var collapsed = !window.IsNull && window.Collapsed;
        if (!window.IsNull)
        {
            this.opacityWindowPosition = window.Pos;
            this.opacityWindowSize = window.Size;
            this.opacityHasBounds = true;
        }
        var hovered = this.opacityHasBounds && ImGui.IsMouseHoveringRect(this.opacityWindowPosition,
            this.opacityWindowPosition + this.opacityWindowSize, false);
        var usingWindow = collapsed || hovered || DateTime.UtcNow - this.opacityLastInteraction < TimeSpan.FromMilliseconds(600);
        ImGui.PushStyleVar(ImGuiStyleVar.Alpha, usingWindow ? 1f : .1f);
    }

    private void PopIdleTransparency() => ImGui.PopStyleVar();

    private void ObserveWindowInteraction()
    {
        this.opacityWindowPosition = ImGui.GetWindowPos();
        this.opacityWindowSize = ImGui.GetWindowSize();
        this.opacityHasBounds = true;
        if (ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows) || ImGui.IsAnyItemActive()
            || ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId)) this.opacityLastInteraction = DateTime.UtcNow;
    }
}
