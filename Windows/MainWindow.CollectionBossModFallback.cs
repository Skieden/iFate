using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private string collectionFallbackTriedKey = "";
    private DateTime collectionFallbackUntil;
    private int collectionFallbackHeld;

    private bool TryBeginCollectionBossModFallback(bool accepted, bool dialogueOpen)
    {
        var state = this.activeFateInteraction;
        if (state is null || this.farmingRun is not { IsPaused: false } || state.FateKey != this.farmingCollectionKey
            || this.GetLiveFateByKey(state.FateKey) is not { } live || !this.IsFateSyncConfirmed(live)
            || this.condition[ConditionFlag.InCombat] || this.IsMountedOrMounting() || !this.bossModIpc.IsAvailable()
            || !this.bossModIpc.CanClearStrategy) return false;
        var held = this.FarmingCollectionHeld(this.farmingCollectionItem);
        if (!FarmingParityPolicy.AllowHandInFallback(this.configuration.FarmingRun.CollectionBossModFallback, held,
            accepted, dialogueOpen || this.IsAnyFateDialogOpen(), this.collectionFallbackTriedKey == state.FateKey)) return false;
        this.collectionFallbackTriedKey = state.FateKey;
        this.StopAnyCombatSession(state, null, clearInteraction: false);
        if (this.farmingOwnsCollectionPath) this.movementIpc.StopPath();
        this.farmingOwnsCollectionPath = false;
        state.BossModCollectionFallback = true;
        state.LevelSyncCompleted = true; // Confirmed against the live FATE above, not inferred from an attempted command.
        if (!this.TryActivateBossModCombat(state, live, preferNpcInteraction: false)
            || !this.bossModIpc.SetStrategy(state.BossModOwnedPreset, IFateBossModPreset.FateHelper, "Hand-in", "Enabled")
            || !this.bossModIpc.SetStrategy(state.BossModOwnedPreset, IFateBossModPreset.FateHelper, "Collect", "Enabled")
            || !this.bossModIpc.SetStrategy(state.BossModOwnedPreset, IFateBossModPreset.Movement, "Destination", "Pathfind"))
        {
            this.StopBossModCombatSession(state, null, clearInteraction: false);
            state.BossModCollectionFallback = false; return false;
        }
        this.farmingOwnedStrategies.Add((state.BossModOwnedPreset, IFateBossModPreset.FateHelper, "Hand-in"));
        this.farmingOwnedStrategies.Add((state.BossModOwnedPreset, IFateBossModPreset.FateHelper, "Collect"));
        this.farmingOwnedStrategies.Add((state.BossModOwnedPreset, IFateBossModPreset.Movement, "Destination"));
        this.collectionDialogue.Reset(); this.farmingCollectionNpc = 0;
        this.collectionTurnInDue = false;
        this.collectionFallbackHeld = held;
        this.collectionFallbackUntil = DateTime.UtcNow.AddSeconds(60);
        this.collectionStage = this.farmingRunStatus = "Standard BossMod is retrying the collection hand-in (60-second limit).";
        return true;
    }

    private bool ProcessCollectionBossModFallback(FateInteractionState state, IFate live, int held)
    {
        if (this.condition[ConditionFlag.InCombat])
        {
            this.StopBossModCombatSession(state, null, clearInteraction: false);
            this.collectionTurnInDue = false;
            this.collectionStage = "Collection fallback interrupted to clear attackers.";
            return false;
        }
        if (!state.BossModCombatActive || !this.configuration.FarmingRun.CollectionBossModFallback)
        { this.PauseFarmingRun(); this.farmingRunStatus = "Collection fallback lost its provider or was disabled; paused."; return true; }
        if (held < this.collectionFallbackHeld)
        {
            if (this.IsAnyFateDialogOpen())
            {
                if (DateTime.UtcNow >= this.collectionFallbackUntil)
                { this.PauseFarmingRun(); this.farmingRunStatus = "BossMod handed in items but dialogue remained open; paused for review."; }
                return true;
            }
            this.StopBossModCombatSession(state, null, clearInteraction: false);
            this.farmingCollectionAttempts = 0; this.collectionTurnInDue = false;
            this.collectionStage = "BossMod hand-in confirmed by objective inventory reduction; resuming normal control.";
            if (held == 0 && live.Progress >= 100) this.ArmFarmingCollectionReward();
            return true;
        }
        if (DateTime.UtcNow >= this.collectionFallbackUntil)
        { this.PauseFarmingRun(); this.farmingRunStatus = "BossMod could not confirm collection hand-in within 60 seconds; paused."; return true; }
        // Provider maintenance still runs through the existing combat session, without a competing iFate NPC path.
        this.ProcessBossModCombatSession(state, live);
        return true;
    }
}
