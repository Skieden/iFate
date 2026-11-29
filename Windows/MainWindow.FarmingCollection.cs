using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Enums;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using iFate.Services;
using NativeGameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private string farmingCollectionKey = "";
    private FateViewModel? farmingCollectionSnapshot;
    private uint farmingCollectionNpc;
    private DateTime farmingCollectionActionAfter;
    private DateTime farmingCollectionApproachStarted;
    private DateTime farmingCollectionRewardUntil;
    private bool farmingCollectionRewardPending;
    private bool farmingOwnsCollectionPath;
    private int farmingCollectionAttempts;
    private uint farmingCollectionItem;
    private readonly NpcInteractionGate collectionNpcOpening = new();

    private void ClearFarmingCollection()
    {
        if (this.activeFateInteraction is { BossModCollectionFallback: true } fallback)
            this.StopBossModCombatSession(fallback, null, clearInteraction: false);
        this.textAdvance.Release(); this.textAdvanceFateKey = "";
        this.collectionDialogue.Reset(); this.collectionRequestSeenAt = default;
        this.collectionNpcOpening.Reset();
        this.collectionTurnInDue = false; this.collectionStage = "Idle";
        this.farmingCollectionApproachStarted = default;
        if (this.farmingOwnsCollectionPath) this.MovementAutomation.movementIpc.StopPath();
        this.farmingOwnsCollectionPath = false;
        this.farmingCollectionRewardPending = false;
        this.farmingCollectionKey = "";
        this.farmingCollectionSnapshot = null;
        this.farmingCollectionNpc = this.farmingCollectionItem = 0;
        this.farmingCollectionAttempts = 0;
        this.collectionFallbackTriedKey = "";
    }

    private unsafe int FarmingCollectionHeld(uint itemId)
    {
        var manager = InventoryManager.Instance(); if (manager == null || itemId == 0) return 0;
        var bag = manager->GetInventoryContainer(InventoryType.KeyItems); if (bag == null || !bag->IsLoaded) return 0;
        var count = 0;
        for (var i = 0; i < bag->Size; i++) { var entry = bag->GetInventorySlot(i); if (entry != null && entry->GetItemId() == itemId) count += (int)entry->GetQuantity(); }
        return count;
    }

    internal unsafe bool TryProcessManagedCollection(FateInteractionState interaction, IFate live)
    {
        if (!this.configuration.FarmingRun.CollectItemsAndHandIn || interaction.Behavior != FateBehaviorType.CollectionObjective) return false;
        var player = this.objectTable.LocalPlayer;
        if (player is null || !this.IsFateSyncConfirmed(live)) return false;
        var context = (FateContext*)live.Address;
        if (context == null || context->ObjectiveNpc == 0) return false;
        if (this.farmingCollectionKey != interaction.FateKey)
        {
            this.ClearFarmingCollection(); this.farmingCollectionKey = interaction.FateKey;
            this.farmingCollectionSnapshot = this.cachedAllFates.FirstOrDefault(f => f.Key == interaction.FateKey) ?? this.lastSeenFates.GetValueOrDefault(interaction.FateKey);
        }
        this.farmingCollectionItem = context->TurnInEventItem != 0 ? context->TurnInEventItem : live.GameData.Value.EventItem.RowId;
        if (!this.AcquireFateTextAdvance(interaction)) return true;
        var held = this.FarmingCollectionHeld(this.farmingCollectionItem);
        var now = DateTime.UtcNow;

        if (interaction.BossModCollectionFallback) return this.ProcessCollectionBossModFallback(interaction, live, held);

        if (context->Progress >= 100 && context->HandInCount > 0 && held == 0)
        { this.ArmFarmingCollectionReward(); return true; }
        if (now < this.farmingCollectionActionAfter) return !this.condition[ConditionFlag.InCombat];
        var handIn = held >= Math.Clamp(this.configuration.FarmingRun.CollectionBatchSize, 1, 99)
            || (held > 0 && (context->Progress >= 100 || live.TimeRemaining is > 0 and <= 60));
        this.collectionTurnInDue = handIn;
        var npc = this.objectTable.FirstOrDefault(obj => obj.EntityId == context->ObjectiveNpc && obj.IsTargetable);
        if (handIn && npc is null && !this.condition[ConditionFlag.InCombat])
        { this.collectionStage = "Waiting for the objective NPC to become available"; this.farmingCollectionActionAfter = now.AddSeconds(3); return true; }
        if (handIn && npc is not null)
        {
            if (this.condition[ConditionFlag.InCombat]) return false;
            this.StopAnyCombatSession(interaction, null, clearInteraction: false);
            if (this.IsMountedOrMounting())
            { this.TryDismount(); this.farmingCollectionActionAfter = now.AddSeconds(1); this.collectionStage = "Dismounting before talking to the objective NPC"; return true; }
            if (!this.IsFateNpcInInteractRange(npc))
            {
                if (this.farmingCollectionApproachStarted == default) this.farmingCollectionApproachStarted = now;
                if (now - this.farmingCollectionApproachStarted > TimeSpan.FromSeconds(40))
                {
                    if (this.farmingOwnsCollectionPath) this.movementIpc.StopPath();
                    this.farmingOwnsCollectionPath = false; this.farmingCollectionApproachStarted = default;
                    if (++this.farmingCollectionAttempts >= 3)
                    {
                        if (this.TryBeginCollectionBossModFallback(false, this.IsAnyFateDialogOpen())) return true;
                        if (this.farmingRun is not null) this.PauseFarmingRun(); else this.StopEverythingFromUi("Cannot reach the collection NPC");
                        this.farmingRunStatus = "Cannot reach the collection NPC; paused.";
                    }
                    this.farmingCollectionActionAfter = now.AddSeconds(2); return true;
                }
                this.collectionStage = "Approaching the objective NPC";
                if (!this.MovementAutomation.movementIpc.IsPathRunning() && !this.MovementAutomation.movementIpc.IsSimpleMovePathfindInProgress())
                    this.farmingOwnsCollectionPath = this.MovementAutomation.movementIpc.PathfindAndMoveTo(npc.Position, false);
                return true;
            }
            this.farmingCollectionApproachStarted = default;
            if (this.condition[ConditionFlag.InCombat]) return false;
            this.StopAnyCombatSession(interaction, null, clearInteraction: false);
            if (this.farmingOwnsCollectionPath) { this.MovementAutomation.movementIpc.StopPath(); this.farmingOwnsCollectionPath = false; }
            if (this.farmingCollectionAttempts >= 3 || this.collectionNpcOpening.Attempts >= 3)
            {
                if (this.TryBeginCollectionBossModFallback(false, this.IsAnyFateDialogOpen())) return true;
                if (this.farmingRun is not null) this.PauseFarmingRun(); else this.StopEverythingFromUi("Collection hand-in failed");
                this.farmingRunStatus = "Collection hand-in could not be confirmed; run paused."; return true;
            }
            var beforeAttempt = this.collectionNpcOpening.Attempts;
            var accepted = this.TryInteractWithFateNpc(npc, interaction, this.collectionNpcOpening);
            if (this.collectionNpcOpening.Attempts > beforeAttempt) ++this.farmingCollectionAttempts;
            if (!accepted) { this.collectionStage = "Preparing and confirming objective NPC interaction"; return true; }
            this.farmingCollectionNpc = npc.EntityId;
            this.collectionDialogue.Begin(held, now);
            this.collectionStage = "Opening objective NPC dialogue";
            this.farmingCollectionActionAfter = now.AddMilliseconds(500);
            return true;
        }
        if (this.condition[ConditionFlag.InCombat]) return false;
        var pickup = this.objectTable.Where(obj => obj.ObjectKind == ObjectKind.EventObj && obj.IsTargetable
                && Vector3.DistanceSquared(obj.Position, live.Position) <= context->Radius * context->Radius
                && ClientInterop.GetGameObjectFateId(obj.Address) == live.FateId)
            .OrderBy(obj => Vector3.DistanceSquared(player.Position, obj.Position)).FirstOrDefault();
        if (pickup is null) return false;
        this.StopAnyCombatSession(interaction, null, clearInteraction: false);
        if (this.IsMountedOrMounting()) { this.TryDismount(); this.farmingCollectionActionAfter = now.AddSeconds(2); return true; }
        if (!this.IsFateNpcInInteractRange(pickup))
        {
            if (!this.MovementAutomation.movementIpc.IsPathRunning() && !this.MovementAutomation.movementIpc.IsSimpleMovePathfindInProgress())
                this.farmingOwnsCollectionPath = this.MovementAutomation.movementIpc.PathfindAndMoveTo(pickup.Position, false);
            return true;
        }
        if (this.farmingOwnsCollectionPath) { this.MovementAutomation.movementIpc.StopPath(); this.farmingOwnsCollectionPath = false; }
        TargetSystem.Instance()->InteractWithObject((NativeGameObject*)pickup.Address);
        this.farmingCollectionActionAfter = now.AddSeconds(2);
        return true;
    }

    private void ArmFarmingCollectionReward()
    {
        if (this.farmingCollectionRewardPending) return;
        this.farmingCollectionRewardPending = true;
        this.farmingCollectionRewardUntil = DateTime.UtcNow.AddMinutes(4);
    }

    private bool DeferFarmingCollectionCredit(FateCompletionRecord record)
    {
        if (this.farmingRun is null || record.Key != this.farmingCollectionKey) return false;
        if (record.Rating == FateCompletionRating.Gold)
        { this.farmingCollectionRewardPending = false; return false; }
        this.ArmFarmingCollectionReward();
        return true;
    }

    private void OnFarmingGoldCompletion(FateCompletionRecord record)
    {
        this.farmingZoneTeleportFailures.Clear();
        if (record.Key == this.farmingCollectionKey) this.farmingCollectionRewardPending = false;
        if (this.farmingRun is null) this.displayLegacySession?.RecordCompletion(record.Key, record.CompletedUtc, record.TerritoryTypeRowId);
        else this.farmingRun.RecordCompletion(record.Key, record.CompletedUtc, record.TerritoryTypeRowId);
    }

    private bool TickFarmingCollectionReward()
    {
        if (!this.farmingCollectionRewardPending) return false;
        if (DateTime.UtcNow >= this.farmingCollectionRewardUntil)
        {
            this.farmingCollectionRewardPending = false;
            this.PauseFarmingRun(); this.farmingRunStatus = "Collection reward was not confirmed; run paused.";
        }
        else this.farmingRunStatus = "Waiting for the collection FATE reward before moving on.";
        return true;
    }
}

