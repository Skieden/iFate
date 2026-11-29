using System.Numerics;
using Dalamud.Bindings.ImGui;
using iFate.Services;

namespace iFate.Windows;
public sealed partial class MainWindow
{
    private static int ResponsiveColumns(float minimum, int maximum)
        => ResponsiveLayout.Columns(ImGui.GetContentRegionAvail().X, minimum * Math.Max(1, ImGui.GetFontSize() / 13), maximum, ImGui.GetStyle().ItemSpacing.X);
    private static void SameLineIfFits(string next)
    {
        var needed = ImGui.CalcTextSize(next).X + ImGui.GetStyle().FramePadding.X * 2 + ImGui.GetStyle().ItemSpacing.X;
        if (ImGui.GetContentRegionAvail().X - ImGui.GetItemRectSize().X >= needed) ImGui.SameLine();
    }
    private static bool DashboardWrappedButton(string id, string label, float minimumHeight)
    {
        var width = Math.Max(1, ImGui.GetContentRegionAvail().X);
        var padding = ImGui.GetStyle().FramePadding;
        var wrap = Math.Max(1, width - padding.X * 2);
        var textHeight = DashboardTextHeight(label, wrap);
        var height = Math.Max(minimumHeight, textHeight + padding.Y * 2);
        var origin = ImGui.GetCursorScreenPos();
        var clicked = ImGui.Button("##" + id, new Vector2(width, height));
        ImGui.GetWindowDrawList().AddText(ImGui.GetFont(), ImGui.GetFontSize(), origin + new Vector2(padding.X, (height - textHeight) / 2),
            ImGui.GetColorU32(ImGuiCol.Text), label, wrap);
        return clicked;
    }
    private static bool ResponsiveCheckbox(string label, ref bool value)
    {
        var changed = ImGui.Checkbox("##" + label, ref value);
        ImGui.SameLine(); ImGui.TextWrapped(label);
        if (ImGui.IsItemClicked()) { value = !value; changed = true; }
        return changed;
    }
    private static bool ResponsiveInputInt(string label, ref int value)
    {
        ImGui.TextWrapped(label); ImGui.SetNextItemWidth(-1);
        return ImGui.InputInt("##" + label, ref value);
    }
    private static bool ResponsiveSliderInt(string label, ref int value, int minimum, int maximum)
    {
        ImGui.TextWrapped(label); ImGui.SetNextItemWidth(-1);
        return ImGui.SliderInt("##" + label, ref value, minimum, maximum);
    }
}
