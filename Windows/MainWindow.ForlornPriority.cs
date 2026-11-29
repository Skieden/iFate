using System.Numerics;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Types;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private bool IsSelectedFateForlorn(IBattleChara candidate, IFate live)
        => CombatPriorityPolicy.IsForlorn(candidate.NameId) && IsBattleNpcObject(candidate) && !this.IsKnownFriendlyBattleNpc(candidate)
            && CombatPriorityPolicy.IsSelectedFateForlorn(candidate.NameId, ClientInterop.GetGameObjectFateId(candidate.Address),
                live.FateId, IsWithinLiveFateCombatBounds(candidate.Position, live));

    internal bool RefreshForlornPriority(FateInteractionState state, IFate live)
    {
        var previous = state.PriorityForlornId;
        var player = this.objectTable.LocalPlayer;
        var targets = player is null || live.StartTimeEpoch == 0 || live.Progress >= 100
            ? [] : this.GetCombatRadarTargets(state, live, player.Position)
                .Where(t => this.IsSelectedFateForlorn(t, live))
                .OrderBy(t => Vector3.DistanceSquared(player.Position, t.Position)).ToArray();
        var id = CombatPriorityPolicy.ForlornTarget(targets.Select(t => (t.GameObjectId, t.NameId)).ToArray(),
            this.targetManager.Target?.GameObjectId ?? 0);
        state.PriorityForlornId = id;
        this.UpdateBossModDamageStrategies(state);
        if (id == 0 || this.IsAnyFateDialogOpen() || this.collectionDialogue.Active) return false;
        if (state.BossModCollectionFallback) this.StopBossModCombatSession(state, null, clearInteraction: false);
        if (this.farmingOwnsCollectionPath) { this.movementIpc.StopPath(); this.farmingOwnsCollectionPath = false; }
        if (state.NpcFateActionMoveActive) this.ResetNpcFateActionState(state, stopMovement: true);
        this.collectionTurnInDue = false;
        var target = targets.First(t => t.GameObjectId == id);
        state.LockedCombatTargetId = id;
        if (this.targetManager.Target?.GameObjectId != id) this.NativeCombat.TrySetNativeCombatTarget(target);
        state.CombatRadarSummary = $"FORLORN PRIORITY: {target.Name}; gathering and collection suspended";
        if (previous != id) this.pluginLog.Information("Forlorn priority acquired {Target} ({ObjectId}) for {Fate}; ordinary targets, gathering and collection yield.",
            target.Name.ToString(), id, state.FateName);
        return true;
    }

    private readonly List<(string Preset, string Module, string Track)> bossModDamageStrategies = [];
    private string bossModDamageStrategyKey = "";
    private readonly StrategyApplicationState bossModDamageApplication = new();
    private string bossModDamageDegraded = "";
    private void ReleaseBossModDamageStrategies()
    {
        foreach (var entry in this.bossModDamageStrategies) this.bossModIpc.ClearStrategy(entry.Preset, entry.Module, entry.Track);
        this.bossModDamageStrategies.Clear(); this.bossModDamageStrategyKey = "";
    }
    private void UpdateBossModDamageStrategies(FateInteractionState state)
    {
        var job = this.objectTable.LocalPlayer?.ClassJob.RowId ?? 0;
        var optimize = this.configuration.FarmingRun.OptimizeFateClearSpeed;
        var gathering = state.Gathering.Phase == TankPullPhase.Gathering;
        var key = $"{state.BossModOwnedPreset}:{state.PriorityForlornId}:{job}:{optimize}:{gathering}";
        if ((!optimize && state.PriorityForlornId == 0) || !state.BossModCombatActive || state.BossModOwnedPreset.Length == 0
            || !this.bossModIpc.CanClearStrategy || !this.bossModIpc.TryGetActivePreset(out var preset) || preset != state.BossModOwnedPreset)
        { this.ReleaseBossModDamageStrategies(); this.bossModDamageApplication.Reset(); this.bossModDamageDegraded = ""; return; }
        if (key == this.bossModDamageStrategyKey) return;
        if (!this.bossModDamageApplication.ShouldAttempt(key, DateTime.UtcNow)) return;
        this.ReleaseBossModDamageStrategies();
        var success = true;
        void Own(string module, string track, string option)
        {
            if (this.bossModIpc.SetStrategy(preset, module, track, option)) this.bossModDamageStrategies.Add((preset, module, track));
            else success = false;
        }
        // Only the private session copy is changed; a custom preset may omit either module.
        foreach (var strategy in BossModDamagePolicy.Plan(job, optimize, gathering, state.PriorityForlornId != 0))
            Own(strategy.Module, strategy.Track, strategy.Option);
        this.bossModDamageApplication.Complete(success, DateTime.UtcNow);
        if (success) { this.bossModDamageStrategyKey = key; this.bossModDamageDegraded = ""; }
        else
        {
            // Retain acknowledged tracks (especially Retarget=Never) while a different track is rejected.
            // Every accepted write remains owned and is released on retry/key change/session cleanup.
            this.bossModDamageDegraded = this.bossModDamageApplication.Exhausted
                ? "BossMod rejected some damage/Forlorn strategies three times; accepted overrides retained. Review supported preset tracks."
                : "BossMod rejected damage/Forlorn strategies; bounded retry pending.";
            this.farmingRunStatus = this.bossModDamageDegraded;
            this.pluginLog.Warning("{StrategyStatus}", this.bossModDamageDegraded);
        }
    }
}
