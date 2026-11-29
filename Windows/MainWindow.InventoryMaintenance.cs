using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Inventory.InventoryEventArgTypes;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private bool maintenanceActive;
    private bool maintenanceDue;
    private volatile bool maintenanceChanged;
    private bool maintenanceReviewAcknowledged;
    private int maintenanceStage;
    private int maintenanceExtractions;
    private nint maintenanceList;
    private nint maintenancePrompt;
    private DateTime maintenanceUntil;
    private DateTime maintenanceNextStep;
    private bool MaintenanceNeedsReview => this.configuration.PendingInventoryMaintenance is not null && !this.maintenanceActive;
    private static bool MaintenanceContractSupported => typeof(UIState).Assembly.GetName().Version?.ToString() == "7.57.0.9480";

    private void OnMaintenanceInventoryChanged(IReadOnlyCollection<InventoryEventArgs> changes)
    { if (this.maintenanceActive) this.maintenanceChanged = true; }

    private void OnMaintenanceAddon(AddonEvent e, AddonArgs args)
    {
        if (this.disposed || !this.maintenanceActive) return;
        if (e == AddonEvent.PostSetup)
        {
            if (args.AddonName == "Materialize" && this.maintenanceStage == 1) this.maintenanceList = args.Addon;
            if (args.AddonName == "MaterializeDialog" && this.maintenanceStage == 2) this.maintenancePrompt = args.Addon;
        }
        this.maintenanceChanged = true;
    }

    private unsafe bool MaintenanceReady()
        => this.clientState.IsLoggedIn && this.objectTable.LocalPlayer is { IsDead: false } && this.playerState.ContentId != 0
            && !this.condition[ConditionFlag.InCombat] && (!this.condition[ConditionFlag.Casting]
                || this.maintenanceActive && this.configuration.PendingInventoryMaintenance is { Submitted: true })
            && !this.condition[ConditionFlag.BetweenAreas] && !this.condition[ConditionFlag.BetweenAreas51]
            && !this.IsMountedOrMounting() && !this.HasAnyActiveAutomationSession()
            && !this.movementIpc.IsPathRunning() && !this.movementIpc.IsSimpleMovePathfindInProgress()
            && !this.movementIpc.IsLifestreamBusy() && !this.IsAnyFateDialogOpen()
            && !AddonInterop.IsAddonVisibleAndReady(this.gameGui.GetAddonByName("SelectYesno"))
            && !this.YieldFarmingToExternalController();

    private unsafe Dictionary<string, int>? MaintenanceBags()
    {
        var manager = InventoryManager.Instance(); if (manager == null) return null;
        Dictionary<string, int> result = [];
        foreach (var type in new[] { InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4 })
        {
            var bag = manager->GetInventoryContainer(type);
            if (bag == null || !bag->IsLoaded || bag->Size != 35) return null;
            for (var i = 0; i < bag->Size; i++)
            {
                var item = bag->GetInventorySlot(i); if (item == null || item->Quantity < 0) return null;
                if (item->ItemId == 0) continue;
                var key = $"{item->ItemId}:{(byte)item->Flags}";
                result[key] = checked(result.GetValueOrDefault(key) + item->Quantity);
            }
        }
        return result;
    }

    private unsafe InventoryItem* MaintenanceEquipment(int slot)
    {
        var inventory = InventoryManager.Instance(); if (inventory == null) return null;
        var equipped = inventory->GetInventoryContainer(InventoryType.EquippedItems);
        return equipped != null && equipped->IsLoaded && slot >= 0 && slot < equipped->Size ? equipped->GetInventorySlot(slot) : null;
    }

    private static unsafe string MaintenanceIdentity(InventoryItem* item)
        => item == null ? "" : $"{item->ItemId}:{(byte)item->Flags}:{item->Quantity}:{item->CrafterContentId}:{item->GlamourId}:"
            + string.Join(',', item->Materia.ToArray()) + ":" + string.Join(',', item->MateriaGrades.ToArray()) + ":" + string.Join(',', item->Stains.ToArray());

    private bool MaintenanceContext(InventoryMaintenanceIntent intent)
        => intent.Character == this.playerState.ContentId && intent.World == this.playerState.CurrentWorld.RowId
            && intent.Job == this.objectTable.LocalPlayer?.ClassJob.RowId && intent.Zone == this.clientState.TerritoryType;

    private unsafe bool TickInventoryMaintenance()
    {
        var settings = this.configuration.FarmingRun;
        if (this.MaintenanceNeedsReview) { this.PauseFarmingRun(); this.farmingRunStatus = "Inventory maintenance needs review in Run plan."; return true; }
        if (this.maintenanceActive)
        {
            var intent = this.configuration.PendingInventoryMaintenance!;
            if (this.farmingRun is not { IsPaused: false, StopAfterCurrent: false } || !this.MaintenanceContext(intent)
                || !this.MaintenanceReady() || DateTime.UtcNow >= this.maintenanceUntil
                || (intent.Kind == InventoryMaintenanceKind.Onion ? !settings.FeedThavnairianOnion : !settings.ExtractEquippedMateria))
            { this.StopInventoryMaintenance(); this.PauseFarmingRun(); this.farmingRunStatus = "Maintenance interrupted or timed out; review inventory before continuing."; return true; }
            this.farmingActionAfter = DateTime.UtcNow.AddSeconds(1);
            if (!this.maintenanceChanged || DateTime.UtcNow < this.maintenanceNextStep) return true;
            this.maintenanceChanged = false;
            this.AdvanceInventoryMaintenance(intent);
            return true;
        }
        if (!this.maintenanceDue || this.farmingRun is not { IsPaused: false, StopAfterCurrent: false }
            || !this.MaintenanceReady() || this.farmingTripNpc is not null || this.farmingBreak.Active) return false;
        this.maintenanceDue = false;
        if (!settings.FeedThavnairianOnion && !settings.ExtractEquippedMateria) return false;
        if (!MaintenanceContractSupported)
        { this.configuration.InventoryMaintenanceLastResult = "Inventory maintenance disabled: unverified client-structs contract."; return false; }
        var bags = this.MaintenanceBags(); if (bags is null) return false;
        var ui = UIState.Instance(); var action = ActionManager.Instance();
        if (ui == null || action == null || action->ActionQueued || action->AnimationLock > 0) return false;
        var companion = ui->Buddy.CompanionInfo;
        var kind = settings.FeedThavnairianOnion && companion.Companion != null && companion.Companion->CurrentHealth > 0
            && companion.Companion->EntityId != 0 && companion.TimeLeft > 0 && !companion.Mounted
            && InventoryMaintenancePolicy.CanFeedOnion(companion.Rank, companion.Stars, companion.CurrentXP, bags.GetValueOrDefault("8166:0"))
                ? InventoryMaintenanceKind.Onion : InventoryMaintenanceKind.Materia;
        if (kind == InventoryMaintenanceKind.Materia && (!settings.ExtractEquippedMateria
            || this.maintenanceExtractions >= Math.Clamp(settings.MateriaExtractionsPerRun, 1, 14) || this.farmingLifecycle is null)) return false;
        if (AddonInterop.IsAddonVisibleAndReady(this.gameGui.GetAddonByName("Materialize"))
            || AddonInterop.IsAddonVisibleAndReady(this.gameGui.GetAddonByName("MaterializeDialog"))) return false;
        var slot = -1;
        if (kind == InventoryMaintenanceKind.Materia)
        {
            for (var i = 0; i < 14; i++)
            {
                var item = this.MaintenanceEquipment(i);
                if (item != null && item->ItemId != 0 && item->Quantity == 1 && item->SpiritbondOrCollectability == 10000) { slot = i; break; }
            }
            if (slot < 0 || action->GetActionStatus(ActionType.GeneralAction, 14) != 0) return false;
            if (InventoryManager.Instance()->GetEmptySlotsInBag() < 1) return false;
        }
        else
        {
            var row = this.dataManager.GetExcelSheet<Item>().GetRowOrDefault(8166);
            if (row is not { CanBeHq: false } onion || onion.ItemAction.RowId != 530
                || onion.ItemAction.Value.Action.RowId != 3292 || action->GetActionStatus(ActionType.Item, 8166, this.objectTable.LocalPlayer!.GameObjectId) != 0) return false;
            var feed = onion.ItemAction.Value.Action.Value;
            if (!feed.CanTargetSelf || feed.CanTargetOwnPet || feed.CanTargetPartyPet || feed.CanTargetHostile
                || feed.CanTargetParty || feed.CanTargetAlly || feed.CanTargetAlliance || feed.TargetArea || feed.CanUseWhileMounted || feed.Cast100ms != 0) return false;
        }
        var equippedItem = this.MaintenanceEquipment(slot);
        var pending = new InventoryMaintenanceIntent { Character = this.playerState.ContentId, World = this.playerState.CurrentWorld.RowId,
            Zone = this.clientState.TerritoryType, Job = this.objectTable.LocalPlayer!.ClassJob.RowId, CreatedUtc = DateTime.UtcNow,
            Kind = kind, Slot = slot, ItemId = kind == InventoryMaintenanceKind.Onion ? 8166u : equippedItem->ItemId,
            EquipmentIdentity = MaintenanceIdentity(equippedItem), Bond = equippedItem == null ? 0 : equippedItem->SpiritbondOrCollectability,
            Rank = companion.Rank, Stars = companion.Stars, CompanionXp = companion.CurrentXP,
            CompanionEntity = companion.Companion == null ? 0 : companion.Companion->EntityId, Bags = bags };
        this.configuration.PendingInventoryMaintenance = pending;
        this.configuration.Save(); // Intent exists before opening UI or consuming an item.
        this.maintenanceActive = true; this.maintenanceStage = kind == InventoryMaintenanceKind.Onion ? 3 : 1;
        this.maintenanceUntil = DateTime.UtcNow.AddSeconds(30); this.maintenanceNextStep = DateTime.UtcNow.AddMilliseconds(500);
        this.maintenanceChanged = false; this.maintenanceList = 0; this.maintenancePrompt = 0;
        this.farmingActionAfter = DateTime.UtcNow.AddSeconds(1);
        if (!this.MaintenanceContext(pending) || !this.MaintenanceReady()) { this.StopInventoryMaintenance(); return true; }
        if (kind == InventoryMaintenanceKind.Onion)
        {
            pending.Submitted = true; this.configuration.Save();
            var beforeSend = ui->Buddy.CompanionInfo;
            var beforeBags = this.MaintenanceBags();
            if (!this.MaintenanceContext(pending) || !this.MaintenanceReady() || beforeSend.Companion == null
                || beforeSend.Companion->EntityId != pending.CompanionEntity || beforeSend.Rank != pending.Rank
                || beforeSend.Stars != pending.Stars || beforeSend.CurrentXP != pending.CompanionXp || beforeBags is null
                || !InventoryMaintenancePolicy.ExactInventoryDelta(pending.Bags, beforeBags, "", 0))
            { this.StopInventoryMaintenance(); return true; }
            if (!action->UseAction(ActionType.Item, 8166, this.objectTable.LocalPlayer.GameObjectId)) this.FinishInventoryMaintenance("Onion request rejected; no retry this opportunity.");
        }
        else
        {
            this.maintenanceExtractions++;
            if (!action->UseAction(ActionType.GeneralAction, 14)) this.FinishInventoryMaintenance("Extraction menu request rejected.");
        }
        return true;
    }

    private unsafe void AdvanceInventoryMaintenance(InventoryMaintenanceIntent pending)
    {
        if (this.maintenanceStage == 1)
        {
            var agent = AgentMaterialize.Instance();
            if (agent == null || !agent->IsAgentActive() || agent->Category != 0 || agent->ItemCount is < 1 or > 14
                || agent->ItemArraySorted == null || this.maintenanceList == 0
                || (nint)this.gameGui.GetAddonByName("Materialize") != this.maintenanceList || !AddonInterop.IsAddonVisibleAndReady(this.maintenanceList)) return;
            var equipped = this.MaintenanceEquipment(pending.Slot);
            if (equipped == null || MaintenanceIdentity(equipped) != pending.EquipmentIdentity || equipped->SpiritbondOrCollectability != 10000) return;
            var index = -1;
            for (var i = 0; i < agent->ItemCount; i++)
            {
                var row = agent->ItemArraySorted[i];
                if (row != null && row->Item == equipped && row->Spiritbond == 10000) { index = i; break; }
            }
            if (index < 0) return;
            this.maintenanceStage = 2;
            var values = stackalloc AtkValue[2]; values[0] = default; values[0].Type = AtkValueType.Int; values[0].Int = 2;
            values[1] = default; values[1].Type = AtkValueType.UInt; values[1].UInt = (uint)index;
            ((AtkUnitBase*)this.maintenanceList)->FireCallback(2, values, false);
            return;
        }
        if (this.maintenanceStage == 2)
        {
            var agent = AgentMaterialize.Instance(); var item = this.MaintenanceEquipment(pending.Slot);
            var dialog = (AddonMaterializeDialog*)this.maintenancePrompt;
            if (dialog == null || agent == null || item == null || agent->Category != 0 || agent->SelectedItem != item
                || MaintenanceIdentity(item) != pending.EquipmentIdentity || item->SpiritbondOrCollectability != 10000
                || (nint)this.gameGui.GetAddonByName("MaterializeDialog") != this.maintenancePrompt
                || !AddonInterop.IsAddonVisibleAndReady(this.maintenancePrompt) || dialog->YesButton == null || !dialog->YesButton->IsEnabled || dialog->ItemName == null) return;
            var name = this.dataManager.GetExcelSheet<Item>().GetRowOrDefault(pending.ItemId)?.Name.ToString();
            if (string.IsNullOrWhiteSpace(name) || !dialog->ItemName->NodeText.ToString().Contains(name, StringComparison.Ordinal)) return;
            var bags = this.MaintenanceBags(); if (bags is null || !InventoryMaintenancePolicy.ExactInventoryDelta(pending.Bags, bags, "", 0)) return;
            pending.Submitted = true; this.configuration.Save(); this.maintenanceStage = 3;
            if (!this.MaintenanceContext(pending) || !this.MaintenanceReady() || agent->SelectedItem != this.MaintenanceEquipment(pending.Slot)
                || MaintenanceIdentity(this.MaintenanceEquipment(pending.Slot)) != pending.EquipmentIdentity)
            { this.StopInventoryMaintenance(); return; }
            if (!FarmingNativeUi.Click((AtkUnitBase*)dialog, dialog->YesButton)) this.StopInventoryMaintenance();
            return;
        }
        var after = this.MaintenanceBags(); if (after is null) return;
        var ui = UIState.Instance(); if (ui == null) return;
        var companion = ui->Buddy.CompanionInfo;
        var source = this.MaintenanceEquipment(pending.Slot);
        var confirmed = pending.Kind == InventoryMaintenanceKind.Onion
            ? companion.Companion != null && companion.Companion->EntityId == pending.CompanionEntity
                && InventoryMaintenancePolicy.OnionReceipt(pending, companion.Rank, companion.Stars, companion.CurrentXP, after)
            : source != null && InventoryMaintenancePolicy.MateriaReceipt(pending, MaintenanceIdentity(source), source->SpiritbondOrCollectability, after,
                id => this.dataManager.GetExcelSheet<Materia>().Any(row => row.Item.Any(item => item.RowId == id)));
        if (confirmed) { this.FinishInventoryMaintenance($"Confirmed {pending.Kind} receipt for item {pending.ItemId}."); this.maintenanceDue = true; }
    }

    private unsafe void CloseOwnedMaintenanceUi()
    {
        if (this.configuration.PendingInventoryMaintenance is not { } intent || !this.MaintenanceContext(intent)) return;
        if (this.maintenancePrompt != 0 && (nint)this.gameGui.GetAddonByName("MaterializeDialog") == this.maintenancePrompt)
            ((AtkUnitBase*)this.maintenancePrompt)->Close(true);
        if (this.maintenanceList != 0 && (nint)this.gameGui.GetAddonByName("Materialize") == this.maintenanceList)
            ((AtkUnitBase*)this.maintenanceList)->Close(true);
    }

    private void FinishInventoryMaintenance(string result)
    {
        this.CloseOwnedMaintenanceUi();
        this.configuration.InventoryMaintenanceLastResult = result;
        var previous = this.configuration.PendingInventoryMaintenance;
        this.configuration.PendingInventoryMaintenance = null;
        try { this.configuration.Save(); } catch { this.configuration.PendingInventoryMaintenance = previous; throw; }
        this.maintenanceActive = false; this.maintenanceList = 0; this.maintenancePrompt = 0;
    }
    private void StopInventoryMaintenance()
    {
        this.maintenanceDue = false;
        if (!this.maintenanceActive) return;
        try { this.CloseOwnedMaintenanceUi(); }
        finally { this.maintenanceActive = false; this.maintenanceReviewAcknowledged = false; }
    }

    private void DrawInventoryMaintenance()
    {
        if (!ImGui.CollapsingHeader("Between-FATE inventory maintenance")) return;
        var settings = this.configuration.FarmingRun;
        var onion = settings.FeedThavnairianOnion;
        if (ImGui.Checkbox("Feed an owned Thavnairian onion when companion rank is capped", ref onion)) { settings.FeedThavnairianOnion = onion; this.configuration.Save(); }
        var materia = settings.ExtractEquippedMateria;
        if (ImGui.Checkbox("Extract materia from fully spiritbonded equipped items", ref materia)) { settings.ExtractEquippedMateria = materia; this.configuration.Save(); }
        var count = settings.MateriaExtractionsPerRun;
        if (ImGui.SliderInt("Maximum extractions per run", ref count, 1, 14)) { settings.MateriaExtractionsPerRun = count; this.configuration.Save(); }
        ImGui.TextWrapped(this.configuration.InventoryMaintenanceLastResult);
        if (!MaintenanceContractSupported) ImGui.TextWrapped("The installed client structures are not verified for inventory maintenance; no inventory actions will be sent.");
        ImGui.TextWrapped("Runs between FATEs only. Requires an inventory receipt before continuing; interruption or uncertain outcome blocks further maintenance and starting a new run until reviewed.");
        if (this.MaintenanceNeedsReview)
        {
            ImGui.TextWrapped($"Pending {this.configuration.PendingInventoryMaintenance!.Kind}: review the inventory and companion/equipment state.");
            ImGui.Checkbox("I have reviewed the inventory outcome", ref this.maintenanceReviewAcknowledged);
            var idle = this.farmingRun is null || this.farmingRun.IsPaused;
            ImGui.BeginDisabled(!this.maintenanceReviewAcknowledged || !idle
                || this.configuration.PendingInventoryMaintenance.Character != this.playerState.ContentId);
            if (ImGui.Button("Acknowledge maintenance review"))
            {
                var pending = this.configuration.PendingInventoryMaintenance;
                this.configuration.PendingInventoryMaintenance = null;
                try { this.configuration.Save(); } catch { this.configuration.PendingInventoryMaintenance = pending; throw; }
                this.configuration.InventoryMaintenanceLastResult = "Uncertain outcome manually reviewed; no automatic retry.";
                this.maintenanceReviewAcknowledged = false;
            }
            ImGui.EndDisabled();
        }
    }
}
