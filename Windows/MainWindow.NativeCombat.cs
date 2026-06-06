using System.Numerics;
using Dalamud.Bindings.ImGui;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    internal NativeCombatService.NativeCombatProfile? GetCurrentNativeCombatProfile()
        => this.NativeCombat.GetCurrentNativeCombatProfile();

    internal bool ShouldUseNativeCombatEngine(FateInteractionState interaction, bool allowOverride = false)
        => this.NativeCombat.ShouldUseNativeCombatEngine(interaction, allowOverride);

    internal bool TryActivateNativeCombat(FateInteractionState interaction, Dalamud.Game.ClientState.Fates.IFate? liveFate, bool preferNpcInteraction, bool allowOverride = false)
        => this.NativeCombat.TryActivateNativeCombat(interaction, liveFate, preferNpcInteraction, allowOverride);

    internal void ProcessNativeCombatSession(FateInteractionState interaction, Dalamud.Game.ClientState.Fates.IFate? liveFate)
        => this.NativeCombat.ProcessNativeCombatSession(interaction, liveFate);

    internal void StopNativeCombatSession(FateInteractionState interaction, string? statusMessage, bool clearInteraction)
        => this.NativeCombat.StopNativeCombatSession(interaction, statusMessage, clearInteraction);

    internal string BuildNativeCombatDetail(FateInteractionState interaction)
        => this.NativeCombat.BuildNativeCombatDetail(interaction);

    internal string GetNativeCombatActionLabel(uint actionId)
        => this.NativeCombat.GetNativeCombatActionLabel(actionId);

    private string BuildNativeCombatEngineSummary()
        => this.NativeCombat.GetCurrentNativeCombatProfile() is { } profile
            ? $"iFate Internal uses built-in target scoring, shared dodge and survival support, hard-target control, and first-party GCD fallbacks through the {profile.Label} profile."
            : "iFate Internal is selected, but the current job does not have a built-in action profile yet.";

    private void DrawNativeCombatEngineSettings()
    {
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "iFate Internal");

        var profile = this.NativeCombat.GetCurrentNativeCombatProfile();
        ImGui.TextColored(
            profile is not null ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.92f, 0.42f, 0.42f, 1f),
            profile is not null
                ? $"Current job is supported by the {profile.Label} internal combat profile."
                : "Current job is not supported yet. Initial internal coverage excludes BLU, VPR, and PCT.");

        ImGui.TextColored(
            new Vector4(0.68f, 0.68f, 0.74f, 1f),
            "This backend keeps combat inside iFate: it scores nearby FATE targets, owns hard-target selection, reuses the shared dodge and spacing layer when combat gets messy, and fires conservative single-target or AoE GCDs without depending on another combat addon.");

        if (this.activeFateInteraction is { NativeCombatActive: true } interactionState)
        {
            ImGui.TextColored(new Vector4(0.52f, 0.82f, 0.95f, 1f), $"Active handoff: {interactionState.FateName}");
            ImGui.TextWrapped(this.NativeCombat.BuildNativeCombatDetail(interactionState));
        }
    }
}
