using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Fates;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using iFate.Services;
using NativeObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private bool npcRangeErrorReported;
    private string npcInteractionBlocker = "No NPC interaction attempted";
    internal unsafe bool IsFateNpcInInteractRange(IGameObject npc)
    {
        var player = this.objectTable.LocalPlayer;
        if (player is null || player.Address == 0 || npc.Address == 0 || !npc.IsTargetable) return false;
        try
        {
            var framework = EventFramework.Instance();
            return framework != null && framework->CheckInteractRange((NativeObject*)player.Address, (NativeObject*)npc.Address, 1, false);
        }
        catch (Exception ex)
        {
            this.npcInteractionBlocker = "Game interaction-range query unavailable";
            if (!this.npcRangeErrorReported) { this.npcRangeErrorReported = true; this.pluginLog.Warning(ex, "NPC range query unavailable; interaction held."); }
            return false;
        }
    }
    internal unsafe IGameObject? ResolveFateStarterNpc(IFate live)
    {
        if (live.Address == 0) return null;
        var context = (FFXIVClientStructs.FFXIV.Client.Game.Fate.FateContext*)live.Address;
        if (context->FateId != live.FateId || context->MotivationNpc == 0) return null;
        var entity = context->MotivationNpc;
        return this.objectTable.FirstOrDefault(o => o.Address != 0 && o.EntityId == entity && o.IsTargetable);
    }
    internal void StopFateNpcAfterFailures(string? detail = null)
    {
        var reason = detail ?? "FATE NPC interaction exhausted three attempts; review readiness and NPC access.";
        if (this.farmingRun is not null) this.PauseFarmingRun(); else this.StopEverythingFromUi(reason);
        this.farmingRunStatus = reason;
    }
    private unsafe bool ReadyForFateNpc()
    {
        if (this.objectTable.LocalPlayer is not { IsDead: false } || this.IsMountedOrMounting() || this.IsInFlight()
            || this.condition[ConditionFlag.Jumping] || this.condition[ConditionFlag.Jumping61]
            || this.condition[ConditionFlag.InCombat] || this.condition[ConditionFlag.Casting]
            || this.condition[ConditionFlag.BetweenAreas] || this.condition[ConditionFlag.BetweenAreas51]
            || this.condition[ConditionFlag.Occupied] || this.condition[ConditionFlag.Occupied30]
            || this.condition[ConditionFlag.OccupiedInEvent] || this.condition[ConditionFlag.OccupiedInQuestEvent]
            || this.condition[ConditionFlag.Occupied33] || this.condition[ConditionFlag.OccupiedInCutSceneEvent]
            || this.condition[ConditionFlag.Occupied38] || this.condition[ConditionFlag.Occupied39]) return false;
        var action = ActionManager.Instance();
        return action != null && action->AnimationLock <= 0;
    }

    internal unsafe bool TryInteractWithFateNpc(IGameObject npc, FateInteractionState state, NpcInteractionGate gate)
        => this.TryInteractWithNpc(npc, gate, state.FateName, () => this.AcquireFateTextAdvance(state) && this.textAdvance.VerifyReady());

    private unsafe bool TryInteractWithNpc(IGameObject npc, NpcInteractionGate gate, string context, Func<bool> acquireDialogue)
    {
        var player = this.objectTable.LocalPlayer;
        if (player is null || npc.Address == 0 || !npc.IsTargetable) { this.npcInteractionBlocker = "Player or NPC unavailable"; return false; }
        if (this.IsAnyFateDialogOpen()) { this.npcInteractionBlocker = "Dialogue already open"; return false; }
        if (!this.IsFateNpcInInteractRange(npc)) { this.npcInteractionBlocker = "Outside game-confirmed interaction range"; return false; }
        if (this.IsMountedOrMounting()) this.TryDismount();
        var now = DateTime.UtcNow;
        var ready = this.ReadyForFateNpc();
        var step = gate.Observe(npc.GameObjectId, this.targetManager.Target?.GameObjectId == npc.GameObjectId, ready, now);
        this.npcInteractionBlocker = ready ? step.ToString() : "Player busy, mounted, airborne, casting, in combat or animation locked";
        if (step == NpcInteractionStep.Target)
        { this.targetManager.Target = npc; return false; }
        if (step != NpcInteractionStep.Interact) return false;
        if (!acquireDialogue()) { this.npcInteractionBlocker = this.textAdvance.Status; return false; }
        var system = TargetSystem.Instance();
        if (system == null) return false;
        // Use the same native interaction entry point/result contract as AutoFateGrind, after confirmed hard targeting.
        var result = system->InteractWithObject((NativeObject*)npc.Address, false);
        gate.Interacted(result, now);
        this.npcInteractionBlocker = result != 0 ? "Interaction accepted; waiting for dialogue" : "Game rejected the interaction";
        if (result == 0) this.pluginLog.Warning("Game rejected NPC interaction {Npc} for {Context}, attempt {Attempt}/3.", npc.Name.ToString(), context, gate.Attempts);
        return result != 0;
    }
}
