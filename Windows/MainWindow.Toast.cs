using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private string? toastMessage;
    private DateTime toastExpirationUtc = DateTime.MinValue;
    private Vector4 toastColor = new(0.2f, 0.6f, 1f, 1f);

    internal void ShowToast(string message, int durationMs = 3000, Vector4? color = null)
    {
        try
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }

            this.toastMessage = message;
            this.toastExpirationUtc = DateTime.UtcNow.AddMilliseconds(Math.Max(200, durationMs));
            this.toastColor = color ?? new Vector4(0.2f, 0.6f, 1f, 1f);
        }
        catch (Exception ex)
        {
            this.ReportRuntimeWarning("UI", "ShowToast failed.", ex);
        }
    }

    private void DrawToastOverlay()
    {
        try
        {
            if (string.IsNullOrEmpty(this.toastMessage))
            {
                return;
            }

            if (DateTime.UtcNow > this.toastExpirationUtc)
            {
                this.toastMessage = null;
                return;
            }

            ImGui.SetNextWindowBgAlpha(0.8f);
            var io = ImGui.GetIO();
            var pos = new Vector2(io.DisplaySize.X - 24f, 20f);
            ImGui.SetNextWindowPos(pos, ImGuiCond.Always, new Vector2(1f, 0f));
            var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;
            ImGui.Begin("iFateToast", flags);
            ImGui.TextColored(this.toastColor, this.toastMessage);
            ImGui.End();
        }
        catch (Exception ex)
        {
            this.ReportRuntimeWarning("UI", "DrawToastOverlay failed.", ex);
        }
    }
}
