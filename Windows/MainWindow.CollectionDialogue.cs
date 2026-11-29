using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private readonly CollectionHandInDialogue collectionDialogue = new();
    private DateTime collectionRequestSeenAt;
    private string collectionStage = "Idle";
    private bool collectionTurnInDue;
    private bool HasPendingCollectionTurnIn(FateInteractionState interaction)
        => this.collectionTurnInDue && this.farmingCollectionKey == interaction.FateKey;

    private bool TryProcessCollectionNpcDialogue()
    {
        if (!this.collectionDialogue.Active) return false;
        var player = this.objectTable.LocalPlayer;
        var npc = this.objectTable.FirstOrDefault(o => o.EntityId == this.farmingCollectionNpc);
        if (player is null || player.IsDead || npc is null
            || Vector3.Distance(player.Position, npc.Position) > npc.HitboxRadius + 5
            || this.condition[ConditionFlag.InCombat]
            || this.targetManager.Target is { } target && target.EntityId != npc.EntityId)
        {
            this.collectionDialogue.Reset(); this.farmingCollectionNpc = 0;
            this.collectionStage = "Interrupted; clearing attackers or reacquiring the objective NPC";
            return false;
        }
        bool Ready(string name, out nint addon)
        {
            addon = this.gameGui.GetAddonByName(name, 1);
            return AddonInterop.IsAddonVisibleAndReady(addon);
        }
        var requestReady = Ready("Request", out var request);
        var menuReady = Ready("ContextIconMenu", out var menu);
        var talkReady = Ready("Talk", out var talk);
        var yesReady = Ready("SelectYesno", out var yes);
        var choiceReady = Ready("SelectString", out var choice);
        var iconReady = Ready("SelectIconString", out var icon);
        var open = requestReady || menuReady || talkReady || yesReady || choiceReady || iconReady;
        var now = DateTime.UtcNow;
        var result = this.collectionDialogue.Observe(this.FarmingCollectionHeld(this.farmingCollectionItem), open, now);
        if (result != HandInDialogueResult.Waiting)
        {
            var accepted = this.collectionDialogue.ItemsAccepted;
            this.collectionDialogue.Reset(); this.farmingCollectionNpc = 0;
            this.collectionRequestSeenAt = default;
            if (result == HandInDialogueResult.Confirmed)
            {
                this.farmingCollectionAttempts = 0;
                this.collectionNpcOpening.Reset();
                this.collectionStage = "Hand-in confirmed; dialogue closed";
                this.pluginLog.Information("Collection NPC accepted the objective items and its dialogue closed.");
                this.farmingCollectionActionAfter = now.AddMilliseconds(750);
            }
            else if (accepted || this.farmingCollectionAttempts >= 3)
            {
                if (this.TryBeginCollectionBossModFallback(accepted, open)) return true;
                var reason = accepted ? "Items accepted but NPC dialogue did not close; paused for review." : "Collection NPC hand-in failed after three attempts.";
                if (this.farmingRun is not null) this.PauseFarmingRun(); else this.StopEverythingFromUi(reason);
                this.collectionStage = this.farmingRunStatus = reason;
            }
            else
            {
                this.collectionStage = "Dialogue closed without accepting items; retrying";
                this.farmingCollectionActionAfter = now.AddSeconds(8);
            }
            return true;
        }
        if (now < this.farmingCollectionActionAfter) return true;
        if (!this.textAdvance.VerifyReady())
        {
            var reason = this.textAdvance.Status;
            if (this.farmingRun is not null) this.PauseFarmingRun(); else this.StopEverythingFromUi(reason);
            this.farmingRunStatus = reason;
            return true;
        }
        this.farmingCollectionActionAfter = now.AddMilliseconds(500);
        unsafe
        {
            if (requestReady)
            {
                if (this.collectionRequestSeenAt == default) this.collectionRequestSeenAt = now;
                var addon = (AddonRequest*)request;
                if (addon->EntryCount != 1)
                { this.collectionStage = "Waiting for the objective item's single-slot request"; return true; }
                if (addon->HandOverButton != null && addon->HandOverButton->IsEnabled)
                {
                    this.collectionStage = "Handing over objective items";
                    _ = FarmingNativeUi.Click((AtkUnitBase*)addon, addon->HandOverButton);
                }
                else if (now - this.collectionRequestSeenAt >= TimeSpan.FromSeconds(2))
                {
                    this.collectionStage = menuReady ? "Selecting the requested objective item" : "Opening the request's item slot";
                    if (menuReady) FarmingNativeUi.SendInts((AtkUnitBase*)menu, false, 0, 0, 1021003, 0, 0);
                    else FarmingNativeUi.SendInts((AtkUnitBase*)addon, false, 2, 0, 0, 0);
                }
                return true;
            }
            this.collectionRequestSeenAt = default;
            if (choiceReady)
            {
                var choices = AddonInterop.ReadSelectStringChoices(choice);
                if (choices.Count > 0) { this.collectionStage = "Choosing the objective NPC turn-in option"; AddonInterop.FireCallbackInt(choice, 0); }
            }
            else if (iconReady)
            {
                var choices = AddonInterop.ReadSelectIconStringChoices(icon);
                if (choices.Count > 0) { this.collectionStage = "Choosing the objective NPC turn-in option"; AddonInterop.FireCallbackInt(icon, 0); }
            }
            else if (yesReady)
            { this.collectionStage = "Confirming the objective NPC hand-in"; AddonInterop.FireCallbackInt(yes, 0); }
            else if (talkReady)
            { this.collectionStage = "Advancing objective NPC dialogue"; AddonInterop.ClickTalkAddon(talk); }
            else this.collectionStage = this.collectionDialogue.ItemsAccepted ? "Items accepted; waiting for dialogue to finish" : "Waiting for the objective NPC dialogue";
        }
        this.SetRouteActionStatus(this.collectionStage, new Vector4(.95f, .82f, .42f, 1));
        return true;
    }
}
