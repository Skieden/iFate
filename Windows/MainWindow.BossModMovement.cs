using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Types;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    // While BossMod fights it is the only movement owner (rotation range, positionals and AOE avoidance).
    // iFate keeps choosing the FATE target and only takes the legs for its randomized sidestep, with
    // BossMod's NormalMovement parked so the two never path at the same time.
    private void ProcessBossModOwnedMobility(FateInteractionState interaction, IFate liveFate)
    {
        var player = this.objectTable.LocalPlayer;
        if (player is null) return;

        var radar = this.BuildCombatRadarSnapshot(interaction, liveFate, player.Position);
        interaction.CombatRadarSummary = radar.Summary;
        if (radar.Focus?.Target is IBattleChara focus
            && FateCombatContinuity.ShouldRestoreTarget(this.targetManager.Target?.Address == focus.Address,
                this.targetManager.Target is IBattleChara { CurrentHp: > 0, IsTargetable: true } current
                    && radar.Contacts.Any(c => c.Target.GameObjectId == current.GameObjectId),
                (DateTime.UtcNow - interaction.LastCombatMobilityRetargetUtc).TotalSeconds))
        {
            _ = this.NativeCombat.TrySetNativeCombatTarget(focus);
            interaction.LastCombatMobilityRetargetUtc = DateTime.UtcNow;
        }

        var sidestepping = this.configuration.EnableCombatMobility
            && this.TryProcessCombatSidestep(interaction, liveFate, this.targetManager.Target?.Position ?? interaction.Destination);
        if (sidestepping)
        {
            this.ParkBossModMovement(interaction);
            return;
        }

        if (interaction.CombatMobilityMoveActive) this.ResetSharedCombatMobility(interaction, stopMovement: true);
        this.ResumeBossModMovement(interaction);
        interaction.CombatMobilityDirective = "BossMod owns combat movement";
    }

    private void ParkBossModMovement(FateInteractionState interaction)
    {
        var preset = interaction.BossModDesiredPresetName;
        if (interaction.BossModMovementParked || preset.Length == 0) return;
        interaction.BossModMovementParked = this.bossModIpc.SetStrategy(preset, IFateBossModPreset.Movement, "Destination", "None");
    }

    private void ResumeBossModMovement(FateInteractionState interaction)
    {
        if (!interaction.BossModMovementParked) return;
        if (interaction.BossModDesiredPresetName.Length > 0)
            this.bossModIpc.ClearStrategy(interaction.BossModDesiredPresetName, IFateBossModPreset.Movement, "Destination");
        interaction.BossModMovementParked = false;
    }

    /// <summary>Installs iFate's FATE preset when needed and returns its name, or empty when BossMod cannot provide it.</summary>
    private string EnsureIFateBossModPreset()
    {
        var name = IFateBossModPreset.Name;
        if (this.bossModIpc.TryGetPreset(name, out _) || this.bossModIpc.CreatePreset(IFateBossModPreset.Create()) && this.bossModIpc.TryGetPreset(name, out _))
            return name;
        return string.Empty;
    }
}
