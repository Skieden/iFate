using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Types;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private readonly FateNpcRoleMemory fateNpcRoles = new();
    internal void RememberFateNpc(FateInteractionState state, IGameObject npc)
    {
        var live = this.GetLiveFateByKey(state.FateKey);
        if (live is not null) this.fateNpcRoles.Remember(this.playerState.ContentId, state.TerritoryTypeRowId, live.FateId, npc.GameObjectId);
    }
    internal unsafe bool IsFateInteractionNpc(IGameObject candidate, IFate live)
    {
        if (candidate.Address == 0 || live.Address == 0) return false;
        if (this.fateNpcRoles.Contains(this.playerState.ContentId, live.TerritoryType.RowId, live.FateId, candidate.GameObjectId)) return true;
        var context = (FFXIVClientStructs.FFXIV.Client.Game.Fate.FateContext*)live.Address;
        if (context->FateId != live.FateId) return false;
        var tracked = this.activeFateInteraction is { } state && state.FateKey == FateDisplayHelpers.BuildFateKey(live)
            && (state.NpcFateActionTargetAddress == candidate.Address || state.CompletedStarterNpcId == candidate.GameObjectId);
        var handIn = context->TurnInEventItem != 0 || live.GameData.Value.EventItem.RowId != 0;
        return NpcDialogueHandoff.IsInteractionNpc(candidate.EntityId, context->MotivationNpc, handIn ? context->ObjectiveNpc : 0, tracked);
    }

    internal bool HasOwnedFateNpcDialogue => this.activeFateInteraction?.NpcDialogue.Active == true;
    internal bool FarmingManuallyPaused => this.farmingRun is { IsPaused: true };

    internal void FinishFateNpcDialogue(FateInteractionState state)
    {
        var owner = state.NpcDialogue.Owner;
        state.CompletedStarterNpcId = owner;
        if (this.targetManager.Target?.GameObjectId == owner) this.targetManager.Target = null;
        this.ResetNpcFateActionState(state, stopMovement: true);
        state.NpcDialogue.Reset();
        if (this.textAdvanceFateKey == state.FateKey)
        { this.textAdvance.Release(); this.textAdvanceFateKey = ""; }
        this.SetRouteActionStatus("NPC dialogue finished; checking encounter sync before combat.", new System.Numerics.Vector4(.6f,.85f,.6f,1));
        if (state.NpcDialogueManualContinuation)
        { this.activeFateInteraction = null; this.farmingRunStatus = "Verified NPC dialogue finished; farming start/pause state unchanged."; }
    }

    internal void AbortFateNpcDialogue(FateInteractionState state, string reason)
    {
        this.ResetNpcFateActionState(state, stopMovement: true);
        state.NpcDialogue.Reset();
        if (this.textAdvanceFateKey == state.FateKey) { this.textAdvance.Release(); this.textAdvanceFateKey = ""; }
        this.StopAnyCombatSession(state, null, clearInteraction: true);
        this.StopFateNpcAfterFailures(reason);
    }

    internal void ContinueCurrentFateNpcDialogue()
    {
        var npc = this.targetManager.Target;
        if (npc is null || !this.HasVisibleNpcDialogue() || !this.IsFateNpcInInteractRange(npc))
            throw new InvalidOperationException("No in-range NPC dialogue is open.");
        var matches = this.fateTable.Where(f => f is not null && this.fateTable.IsValid(f)
            && f.TerritoryType.RowId == this.clientState.TerritoryType && this.IsFateInteractionNpc(npc, f)).ToArray();
        if (matches.Length != 1) throw new InvalidOperationException("The current NPC does not uniquely match a live FATE starter/objective.");
        var live = matches[0]!;
        if (this.activeFateInteraction is { } previous) this.StopAnyCombatSession(previous, null, clearInteraction: false);
        this.targetManager.Target = npc;
        var state = new FateInteractionState { FateKey = FateDisplayHelpers.BuildFateKey(live), FateName = live.Name.ToString(),
            TerritoryTypeRowId = live.TerritoryType.RowId, Destination = live.Position, Keywords = [live.Name.ToString()], ArmedUtc = DateTime.UtcNow,
            Behavior = FateBehaviorType.GenericCombat, NpcDialogueManualContinuation = true, NpcFateActionTargetAddress = npc.Address,
            NpcFateActionTargetName = npc.Name.ToString(), NpcFateActionTargetPosition = npc.Position };
        state.NpcDialogue.Begin(npc.GameObjectId, DateTime.UtcNow);
        this.RememberFateNpc(state, npc);
        this.activeFateInteraction = state;
        this.farmingRunStatus = "Continuing the verified FATE NPC dialogue; farming start/pause state is unchanged.";
    }
}
