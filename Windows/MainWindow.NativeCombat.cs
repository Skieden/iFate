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
        => false; // Legacy starter-attack execution is never a full-rotation fallback.

    internal void ProcessNativeCombatSession(FateInteractionState interaction, Dalamud.Game.ClientState.Fates.IFate? liveFate)
        => this.NativeCombat.ProcessNativeCombatSession(interaction, liveFate);

    internal void StopNativeCombatSession(FateInteractionState interaction, string? statusMessage, bool clearInteraction)
        => this.NativeCombat.StopNativeCombatSession(interaction, statusMessage, clearInteraction);

    internal string BuildNativeCombatDetail(FateInteractionState interaction)
        => this.NativeCombat.BuildNativeCombatDetail(interaction);

    internal string GetNativeCombatActionLabel(uint actionId)
        => this.NativeCombat.GetNativeCombatActionLabel(actionId);

    private string BuildNativeCombatEngineSummary()
        => "iFate controls targeting and movement; full job skill execution delegates to RSR, then Wrath, then a ready BossMod preset. Basic attack fallback is disabled.";

    private void DrawNativeCombatEngineSettings()
    {
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "iFate Internal");

        ImGui.TextWrapped("iFate owns FATE targeting, positioning and sync. Skill execution delegates to a full job rotation: Rotation Solver first, then Wrath Combo, then a ready BossMod preset.");
        ImGui.TextWrapped("No basic attack fallback is used. If no full rotation provider is ready, the encounter waits and reports the missing backend. Available skills still depend on level sync, unlocks and the provider's rotation settings.");
        this.DrawAdaptiveCombatEngineSettings();
    }
}
