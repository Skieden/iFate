using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private static readonly WindowSizeConstraints BooksControlPanelWindowSizeConstraints = new()
    {
        MinimumSize = new Vector2(420f, 360f),
        MaximumSize = new Vector2(760f, 980f),
    };

    private void ToggleBooksControlPanelWindow()
        => this.animusBooksControlPanelWindow.IsOpen = !this.animusBooksControlPanelWindow.IsOpen;

    private void DrawBooksControlPanelToggleButton(bool fullWidth)
    {
        var label = this.animusBooksControlPanelWindow.IsOpen
            ? "Hide books panel"
            : "Open books panel";
        var size = fullWidth ? new Vector2(-1f, 0f) : new Vector2(152f, 0f);
        if (ImGui.Button(label, size))
        {
            this.ToggleBooksControlPanelWindow();
        }
    }

    private void DrawBooksControlPanelWindowContents()
    {
        this.TickRuntimeForCurrentUiFrame();
        this.SyncInventoryProgress();

        var playerName = this.playerState.CharacterName.Length > 0 ? this.playerState.CharacterName : "Adventurer";
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Animus books");
        ImGui.SameLine(0f, 8f);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Build {this.buildVersion}");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{playerName}  |  Standalone relic-book automation and routing controls.");

        if (!string.IsNullOrWhiteSpace(this.routeActionStatus))
        {
            ImGui.TextColored(this.routeActionStatusColor, this.routeActionStatus);
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        this.DrawAnimusAutomationStandaloneControlPanel();
    }

    private sealed class AnimusBooksControlPanelWindow : Window
    {
        private readonly MainWindow owner;

        public AnimusBooksControlPanelWindow(MainWindow owner)
            : base("iFate Books Control Panel###iFateAnimusBooksControlPanel")
        {
            this.owner = owner;
            this.SizeConstraints = BooksControlPanelWindowSizeConstraints;
        }

        public override void Draw()
        {
            this.owner.DrawBooksControlPanelWindowContents();
        }
    }
}