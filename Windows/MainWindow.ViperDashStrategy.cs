using System.Numerics;
using Dalamud.Game.ClientState.Objects.Types;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private string viperDashPreset = "";
    private string viperDashOption = "";
    private void ReleaseViperDashStrategy()
    {
        if (this.viperDashPreset.Length > 0) this.bossModIpc.ClearStrategy(this.viperDashPreset, IFateBossModPreset.Viper, "Slither");
        this.viperDashPreset = this.viperDashOption = "";
    }

    private void UpdateViperDashStrategy(FateInteractionState state)
    {
        var player = this.objectTable.LocalPlayer;
        if (!this.configuration.FarmingRun.LimitViperDashDistance || player?.ClassJob.RowId != 41
            || !state.BossModCombatActive || state.BossModOwnedPreset.Length == 0
            || !this.bossModIpc.TryGetActivePreset(out var preset) || preset != state.BossModOwnedPreset
            || !this.bossModIpc.CanClearStrategy)
        { this.ReleaseViperDashStrategy(); return; }
        var target = this.targetManager.Target as IBattleChara;
        var distance = target is null ? float.NaN : Vector3.Distance(player.Position, target.Position) - player.HitboxRadius - target.HitboxRadius;
        var safe = target is { IsTargetable: true, CurrentHp: > 0 } && !state.BossModCollectionFallback
            && IsHostileBattleNpcObject(target)
            && !state.CombatDodgeCommitted && !state.SidestepBlocking && this.activeCombatHazards.Count == 0;
        var option = FarmingParityPolicy.ViperDash(distance, this.configuration.FarmingRun.ViperDashMinimumDistance, safe);
        if (this.viperDashPreset == preset && this.viperDashOption == option) return;
        if (this.viperDashPreset != preset) this.ReleaseViperDashStrategy();
        if (this.bossModIpc.SetStrategy(preset, IFateBossModPreset.Viper, "Slither", option))
        { this.viperDashPreset = preset; this.viperDashOption = option; }
    }
}
