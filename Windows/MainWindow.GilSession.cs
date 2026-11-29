using Dalamud.Bindings.ImGui;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private DateTime lastGilObservationUtc = DateTime.MinValue;

    private void ObserveGilSession()
    {
        if (this.playerState.ContentId == 0 || !ClientInterop.TryGetGil(out var balance)) return;
        this.configuration.GilSession ??= new GilSessionCounter();
        if (this.configuration.GilSession.Observe(this.playerState.ContentId, balance, DateTime.UtcNow)) this.configuration.Save();
    }

    private void DrawGilSession()
    {
        var gil = this.configuration.GilSession;
        if (gil is not { Initialized: true }) return;
        ImGui.TextColored(gil.Net >= 0 ? new Vector4(.44f, .86f, .58f, 1) : new Vector4(.95f, .55f, .45f, 1),
            $"Gil made +{gil.Gained:N0}  |  Spent {gil.Spent:N0}  |  Net {gil.Net:+#,0;-#,0;0}");
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Session wallet changes, including rewards, other income and expenses. Counts continue across plugin reloads; changing character starts a new session.");
        ImGui.SameLine();
        if (ImGui.SmallButton("Reset gil") && ClientInterop.TryGetGil(out var balance))
        {
            gil.Reset(this.playerState.ContentId, balance, DateTime.UtcNow);
            this.configuration.Save();
        }
    }
}
