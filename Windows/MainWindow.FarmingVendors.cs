using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using iFate.Services;
using Lumina.Excel.Sheets;
using NativeGameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private FarmingNpc? farmingTripNpc;
    private bool farmingTripAtGemstoneCap;
    private bool farmingTripRepair;
    private bool farmingTripGreens;
    private uint farmingTripReturnZone;
    private DateTime farmingTripDeadline;
    private DateTime farmingTripActionAfter;
    private bool farmingTripReturning;
    private uint farmingPurchaseItem;
    private int farmingPurchaseBefore;
    private int farmingPurchaseQuantity;
    private uint farmingPurchaseWalletBefore;
    private uint farmingPurchaseCost;
    private DateTime farmingPurchaseAt;
    private bool farmingTripHadPurchase;
    private bool farmingTripConfirmed;
    private bool farmingPurchasePromptExpected;
    private bool farmingOwnsNpcPath;
    private readonly NpcInteractionGate vendorNpcOpening = new();

    private void BeginFarmingTrip(FarmingNpc npc, bool repair)
    {
        this.vendorNpcOpening.Reset();
        this.farmingTripAtGemstoneCap = false;
        this.farmingTripGreens = false;
        this.farmingTradeSpent = 0;
        this.farmingTradePurchased = 0;
        this.farmingVisitedTradeVendors.Clear();
        this.farmingVendorMenuIndex = npc.MenuIndex;
        this.farmingVendorMenuCount = 0;
        this.farmingTripNpc = npc;
        this.farmingTripRepair = repair;
        this.farmingTripReturnZone = this.clientState.TerritoryType;
        this.farmingTripDeadline = DateTime.UtcNow.AddMinutes(4);
        this.farmingTripActionAfter = DateTime.MinValue;
        this.farmingTripReturning = false;
        this.farmingTripHadPurchase = false;
        this.farmingTripConfirmed = false;
        this.farmingPurchaseItem = 0;
        this.farmingPurchasePromptExpected = false;
        this.farmingRunStatus = $"Travelling to {npc.Name}.";
    }

    private void CancelFarmingTrip()
    {
        this.vendorNpcOpening.Reset();
        if (this.farmingOwnsNpcPath) this.MovementAutomation.movementIpc.StopPath();
        this.farmingVisitedTradeVendors.Clear();
        this.farmingTripNpc = null;
        this.farmingTripAtGemstoneCap = false;
        this.farmingTripGreens = false;
        this.farmingOwnsNpcPath = false;
        this.farmingPurchaseItem = 0;
        this.farmingPurchasePromptExpected = false;
    }

    private unsafe void TickFarmingTrip()
    {
        if (this.farmingTripNpc is not { } npc) return;
        var now = DateTime.UtcNow;
        if (now > this.farmingTripDeadline)
        { this.CancelFarmingTrip(); this.PauseFarmingRun(); this.farmingRunStatus = "Vendor trip timed out; run paused."; return; }
        if (now < this.farmingTripActionAfter) return;
        if (this.farmingTripReturning)
        {
            if (this.clientState.TerritoryType == this.farmingTripReturnZone)
            {
                var wasCapTrip = this.farmingTripAtGemstoneCap;
                this.CancelFarmingTrip();
                if (wasCapTrip) this.farmingRunStatus = $"Back in {this.GetZoneName(this.clientState.TerritoryType)}; gemstone shopping completed, FATE farming resumed.";
                return;
            }
            var hint = this.EnumerateAetheryteHints(this.farmingTripReturnZone).OrderBy(h => h.GilCost).FirstOrDefault();
            if (hint is null) { this.CancelFarmingTrip(); this.PauseFarmingRun(); this.farmingRunStatus = "No unlocked return aetheryte; run paused."; return; }
            this.TryTeleportToAetheryte(hint); this.farmingTripActionAfter = now.AddSeconds(20); return;
        }
        var position = new Vector3(npc.X, npc.Y, npc.Z);
        if (this.clientState.TerritoryType != npc.Zone)
        {
            var hint = this.GetNearestAetheryteHint(npc.Zone, position);
            if (hint is null) { this.CancelFarmingTrip(); this.PauseFarmingRun(); this.farmingRunStatus = "Vendor zone is not unlocked."; return; }
            this.TryTeleportToAetheryte(hint); this.farmingTripActionAfter = now.AddSeconds(20); return;
        }
        if (this.IsMountedOrMounting()) { this.TryDismount(); this.farmingTripActionAfter = now.AddSeconds(2); return; }
        var target = this.objectTable.FirstOrDefault(o => o.BaseId == npc.BaseId && o.ObjectKind == ObjectKind.EventNpc);
        var destination = target?.Position ?? position;
        if (target is null ? Vector3.Distance(this.objectTable.LocalPlayer!.Position, destination) > 3 : !this.IsFateNpcInInteractRange(target))
        {
            if (!this.MovementAutomation.movementIpc.IsPathRunning() && !this.MovementAutomation.movementIpc.IsSimpleMovePathfindInProgress())
                this.farmingOwnsNpcPath = this.MovementAutomation.movementIpc.PathfindAndMoveTo(destination, false);
            return;
        }
        if (this.farmingOwnsNpcPath) { this.MovementAutomation.movementIpc.StopPath(); this.farmingOwnsNpcPath = false; }
        this.farmingTripActionAfter = now.AddSeconds(1);
        if (!this.AcquireVendorTextAdvance()) return;
        // A modal confirmation can make the shop temporarily not ready. Finish
        // our pending transaction before reopening menus or interacting again.
        if (!this.farmingTripRepair && !this.farmingTripGreens && this.farmingPurchaseItem != 0)
        {
            var pendingShop = this.gameGui.GetAddonByName("ShopExchangeCurrency", 1);
            this.TickFarmingPurchase((AtkUnitBase*)(nint)pendingShop);
            return;
        }
        if (this.farmingTripRepair)
        {
            var addon = this.gameGui.GetAddonByName("Repair", 1);
            var agent = AgentRepair.Instance();
            if (addon != nint.Zero && AddonInterop.IsAddonFullyLoadedAndReady(addon) && agent != null && !agent->UseSelfRepair)
            {
                if (this.LowestFarmingGearCondition() > this.configuration.FarmingRun.RepairAtPercent)
                { ((AtkUnitBase*)(nint)addon)->Close(true); this.CompleteFarmingTrip(); return; }
                var repair = RepairManager.Instance();
                if (repair != null) repair->RepairEquipped(true);
                return;
            }
        }
        else if (this.farmingTripGreens)
        {
            var gilShop = this.gameGui.GetAddonByName("Shop", 1);
            if (gilShop != nint.Zero && AddonInterop.IsAddonFullyLoadedAndReady(gilShop))
            { this.TickFarmingGreensPurchase((AtkUnitBase*)(nint)gilShop); return; }
        }
        else
        {
            var shop = this.gameGui.GetAddonByName("ShopExchangeCurrency", 1);
            if (shop != nint.Zero && AddonInterop.IsAddonFullyLoadedAndReady(shop))
            { this.TickFarmingPurchase((AtkUnitBase*)(nint)shop); return; }
        }
        if (this.farmingTripGreens)
        {
            var choicesAddon = this.gameGui.GetAddonByName("SelectString", 1);
            if (choicesAddon != nint.Zero && AddonInterop.IsAddonFullyLoadedAndReady(choicesAddon))
            {
                var choices = AddonInterop.ReadSelectStringChoices(choicesAddon);
                if (npc.MenuIndex >= 0 && npc.MenuIndex < choices.Count) AddonInterop.FireCallbackInt(choicesAddon, npc.MenuIndex);
                return;
            }
        }
        var menu = this.gameGui.GetAddonByName("SelectIconString", 1);
        if (menu != nint.Zero && AddonInterop.IsAddonFullyLoadedAndReady(menu))
        {
            var choices = AddonInterop.ReadSelectIconStringChoices(menu);
            this.farmingVendorMenuCount = ((FFXIVClientStructs.FFXIV.Client.UI.AddonSelectIconString*)(nint)menu)->PopupMenu.EntryCount;
            var menuIndex = this.farmingTripRepair ? npc.MenuIndex : this.farmingVendorMenuIndex;
            if (menuIndex >= 0 && menuIndex < this.farmingVendorMenuCount) AddonInterop.FireCallbackInt(menu, menuIndex);
            return;
        }
        if (target is not null)
        {
            if (this.vendorNpcOpening.Attempts >= 3)
            { this.CancelFarmingTrip(); this.PauseFarmingRun(); this.farmingRunStatus = "Vendor NPC did not open after three interaction attempts; paused."; return; }
            this.TryInteractWithNpc(target, this.vendorNpcOpening, npc.Name, this.AcquireVendorTextAdvance);
        }
    }

    private void CompleteFarmingTrip()
    {
        if (!this.farmingTripRepair && !this.farmingTripGreens)
        {
            if (this.ContinueAutomaticTradeTrip()) return;
            if (!this.farmingTripAtGemstoneCap && this.configuration.FarmingRun.StopAfterTrading && this.farmingTripHadPurchase) { this.FinishFarmingRun("Gemstone trade completed", false); return; }
        }
        this.farmingTripReturning = true;
        this.farmingRepairAttempts = 0;
        this.farmingTripActionAfter = DateTime.UtcNow.AddSeconds(3);
    }

    private unsafe int LowestFarmingGearCondition()
    {
        var inventory = InventoryManager.Instance();
        if (inventory == null) return 100;
        var equipment = inventory->GetInventoryContainer(InventoryType.EquippedItems);
        if (equipment == null || !equipment->IsLoaded) return 100;
        var lowest = 30000;
        for (var i = 0; i < equipment->Size; i++)
        { var item = equipment->GetInventorySlot(i); if (item != null && item->ItemId != 0) lowest = Math.Min(lowest, item->Condition); }
        return lowest / 300;
    }

    private unsafe void TickFarmingPurchase(AtkUnitBase* addon)
    {
        var now = DateTime.UtcNow;
        if (this.farmingPurchaseItem != 0)
        {
            var item = this.farmingPurchaseItem;
            if (GemstoneCapTradePolicy.PurchaseConfirmed(this.farmingPurchaseBefore, ClientInterop.GetInventoryItemCount(item),
                this.farmingPurchaseQuantity, this.farmingPurchaseWalletBefore, this.GetBicolorGemstoneCount(), this.farmingPurchaseCost))
            { this.farmingTradeSpent += this.farmingPurchaseCost; this.farmingTradePurchased += this.farmingPurchaseQuantity; this.farmingPurchaseItem = 0; this.farmingPurchasePromptExpected = false; this.farmingTripHadPurchase = true; return; }
            var confirm = this.gameGui.GetAddonByName("SelectYesno", 1);
            if (!this.farmingTripConfirmed)
            {
                var verifiedShop = addon != null && addon->IsVisible && addon->IsFullyLoaded() && addon->AtkValues != null
                    && addon->AtkValuesCount >= 1311
                    && addon->AtkValues[87].UInt == this.dataManager.GetExcelSheet<Item>().GetRow(BicolorGemstoneItemId).Icon;
                var matchingItem = false;
                if (verifiedShop && FarmingTradePolicy.TryShopEntryCount(addon->AtkValues[4].UInt, addon->AtkValuesCount, out var entries))
                    for (var index = 0; index < entries; index++)
                        if (addon->AtkValues[1066 + index].UInt == item
                            && (ulong)addon->AtkValues[456 + index].UInt * (uint)this.farmingPurchaseQuantity == this.farmingPurchaseCost)
                        { matchingItem = true; break; }
                var visible = AddonInterop.IsAddonVisibleAndReady(confirm);
                if (FarmingTradePolicy.CanConfirmOwnedGemstonePurchase(item, this.farmingPurchaseQuantity, this.farmingPurchaseCost,
                    this.farmingPurchaseWalletBefore, this.GetBicolorGemstoneCount(), this.farmingPurchasePromptExpected,
                    visible, verifiedShop, matchingItem, now - this.farmingPurchaseAt))
                {
                    // The verified game prompt is "Exchange ... for the following item?";
                    // the item's name is rendered separately, not in PromptText.
                    var prompt = AddonInterop.ReadYesNoPrompt(confirm);
                    var yesNo = (AddonSelectYesno*)(nint)confirm;
                    if (FarmingNativeUi.Click((AtkUnitBase*)yesNo, yesNo->YesButton))
                    {
                        this.farmingTripConfirmed = true;
                        this.pluginLog.Information("Confirmed owned gemstone exchange: item={Item}, quantity={Quantity}, cost={Cost}, prompt={Prompt}",
                            item, this.farmingPurchaseQuantity, this.farmingPurchaseCost, prompt ?? "");
                    }
                }
            }
            if (now - this.farmingPurchaseAt > TimeSpan.FromSeconds(12))
            { this.CancelFarmingTrip(); this.PauseFarmingRun(); this.farmingRunStatus = "Purchase was not confirmed by inventory change; run paused."; }
            return;
        }
        if (addon == null || !addon->IsVisible || !addon->IsReady || addon->AtkValues == null || addon->AtkValuesCount < 1311 || !FarmingTradePolicy.TryShopEntryCount(addon->AtkValues[4].UInt, addon->AtkValuesCount, out var count)) return;
        if (AddonInterop.IsAddonVisibleAndReady(this.gameGui.GetAddonByName("SelectYesno", 1)))
        { this.farmingRunStatus = "An existing confirmation must finish before iFate starts another purchase."; return; }
        // Verify the currency icon against the game's gemstone item; never buy from another currency shop.
        var icon = this.dataManager.GetExcelSheet<Item>().GetRow(BicolorGemstoneItemId).Icon;
        if (addon->AtkValues[87].UInt != icon)
        { this.CancelFarmingTrip(); this.PauseFarmingRun(); this.farmingRunStatus = "This shop does not use Bicolor Gemstones."; return; }
        var settings = this.configuration.FarmingRun;
        foreach (var order in settings.TradeOrders)
        {
            var owned = ClientInterop.GetInventoryItemCount(order.ItemId);
            var wanted = this.FarmingTradeNeed(order);
            if (order.ItemId == 0 || wanted <= 0 || !this.farmingShopCatalog.TryGetValue(order.ItemId, out var catalogItem)) continue;
            for (var i = 0; i < count; i++)
            {
                if (addon->AtkValues[1066 + i].UInt != order.ItemId) continue;
                var cost = addon->AtkValues[456 + i].UInt;
                var wallet = this.GetBicolorGemstoneCount();
                var quantity = FarmingTradePolicy.PurchaseQuantity(wallet, cost, wanted, settings, this.farmingTradeSpent, this.farmingTradePurchased);
                quantity = this.LimitFarmingPurchaseToInventory(catalogItem, quantity);
                if (quantity <= 0) continue;
                var values = stackalloc AtkValue[3];
                values[0].Type = FFXIVClientStructs.FFXIV.Component.GUI.AtkValueType.Int; values[0].Int = 0;
                values[1].Type = FFXIVClientStructs.FFXIV.Component.GUI.AtkValueType.UInt; values[1].UInt = addon->AtkValues[1310 + i].UInt;
                values[2].Type = FFXIVClientStructs.FFXIV.Component.GUI.AtkValueType.Int; values[2].Int = quantity;
                this.farmingPurchaseItem = order.ItemId; this.farmingPurchaseBefore = owned; this.farmingPurchaseAt = now; this.farmingTripConfirmed = false;
                this.farmingPurchaseQuantity = quantity;
                this.farmingPurchaseWalletBefore = wallet;
                this.farmingPurchaseCost = cost * (uint)quantity;
                this.farmingPurchasePromptExpected = true;
                addon->FireCallback(3, values, true);
                return;
            }
        }
        addon->Close(true);
        if (this.farmingVendorMenuIndex + 1 < this.farmingVendorMenuCount - 1)
        { this.farmingVendorMenuIndex++; this.farmingTripActionAfter = now.AddSeconds(2); return; }
        if (!this.farmingTripHadPurchase && this.ContinueAutomaticTradeTrip()) return;
        if (!this.farmingTripHadPurchase)
        { this.CancelFarmingTrip(); this.PauseFarmingRun(); this.farmingRunStatus = "No requested item could be bought here; check the list, unlocks and gemstone balance."; return; }
        this.CompleteFarmingTrip();
    }

    private unsafe int LimitFarmingPurchaseToInventory(FarmingShopItem item, int requested)
    {
        var inventory = InventoryManager.Instance();
        if (inventory is null) return 0;
        var empty = 0; long partial = 0;
        foreach (var type in new[] { InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4 })
        {
            var bag = inventory->GetInventoryContainer(type);
            if (bag is null || !bag->IsLoaded) return 0;
            for(var i=0;i<bag->Size;i++)
            {
                var slot=bag->GetInventorySlot(i);
                if(slot is null) continue;
                if(slot->ItemId==0) empty++;
                else if(slot->GetItemId()==item.ItemId) partial+=Math.Max(0L,(long)item.StackSize-slot->Quantity);
            }
        }
        return FarmingTradePolicy.LimitToInventory(requested,item.StackSize,empty,partial,item.Unique);
    }

    private FarmingNpc? CaptureFarmingNpc()
    {
        var target = this.targetManager.Target;
        if (target is null || target.ObjectKind != ObjectKind.EventNpc) return null;
        return new() { BaseId = target.BaseId, Zone = this.clientState.TerritoryType, Name = target.Name.ToString(), X = target.Position.X, Y = target.Position.Y, Z = target.Position.Z };
    }

    private void DrawFarmingVendors(bool includeRepair = true)
    {
        var s = this.configuration.FarmingRun;
        ImGui.TextWrapped("At 1,500 gemstones, iFate stops choosing FATEs, buys needed items in list order, then returns to the original zone and resumes. If nothing can be purchased, the run pauses here.");
        this.DrawFarmingTradeCatalog(includeRepair);
        var changed = false;
        if (includeRepair && ImGui.Button(this.FarmingLabel("Use targeted NPC as repair mender"))) { s.RepairNpc = this.CaptureFarmingNpc(); changed = true; }
        if (includeRepair) ImGui.TextUnformatted(s.RepairNpc?.Name ?? "No repair mender saved.");
        if (ImGui.Button(this.FarmingLabel("Use targeted NPC as gemstone vendor"))) { s.GemstoneVendor = this.CaptureFarmingNpc(); changed = true; }
        ImGui.TextUnformatted(s.GemstoneVendor?.Name ?? "No gemstone vendor saved.");
        foreach (var (npc, label) in new[] { (s.RepairNpc, "Repair menu option (0-based)"), (s.GemstoneVendor, "Trade menu option (0-based)") })
        { if (npc is null || !includeRepair && label.StartsWith("Repair", StringComparison.Ordinal)) continue; var index = npc.MenuIndex; if (ImGui.InputInt(this.FarmingLabel(label), ref index)) { npc.MenuIndex = Math.Clamp(index, 0, 20); changed = true; } }
        var threshold = s.TradeThreshold; if (ImGui.SliderInt(this.FarmingLabel("Trade at gemstones"), ref threshold, 1, 1500)) { s.TradeThreshold = threshold; changed = true; }
        for (var i = 0; i < s.TradeOrders.Count; i++)
        {
            ImGui.PushID(i); var order = s.TradeOrders[i]; var item = (int)order.ItemId; var quantity = order.TargetQuantity;
            if (this.farmingShopCatalog.TryGetValue(order.ItemId, out var catalogItem))
            {
                ImGui.TextWrapped($"{catalogItem.Name} | {catalogItem.Cost} gemstones each | Owned: {ClientInterop.GetInventoryItemCount(order.ItemId)}");
                ImGui.TextWrapped($"Sellers: {this.FarmingSellerLabel(catalogItem)}");
                ImGui.TextWrapped(this.FarmingTradeNeed(order) == 0 ? "Target satisfied / already learned" : order.TargetQuantity == 0 ? "Repeat purchases while spending limits allow" : $"Still needed: {this.FarmingTradeNeed(order)}");
            }
            else ImGui.TextColored(new Vector4(.95f,.55f,.4f,1), order.ItemId == 0 ? "Choose an item from the gemstone catalogue." : $"Item {order.ItemId} is not in the gemstone catalogue; it will not be purchased.");

            if (ImGui.InputInt(this.FarmingLabel("Carried quantity target"), ref quantity)) { order.TargetQuantity = Math.Clamp(quantity, 0, 9999); changed = true; }
            ImGui.BeginDisabled(i == 0);
            if (ImGui.SmallButton("Move up")) { (s.TradeOrders[i - 1], s.TradeOrders[i]) = (s.TradeOrders[i], s.TradeOrders[i - 1]); changed = true; }
            ImGui.EndDisabled(); ImGui.SameLine(); ImGui.BeginDisabled(i == s.TradeOrders.Count - 1);
            if (ImGui.SmallButton("Move down")) { (s.TradeOrders[i + 1], s.TradeOrders[i]) = (s.TradeOrders[i], s.TradeOrders[i + 1]); changed = true; }
            ImGui.EndDisabled(); ImGui.SameLine();
            if (ImGui.SmallButton("Archive") && FarmingComparisonPolicies.ArchiveOrder(s.TradeOrders, s.ArchivedTradeOrders, i)) { i--; changed = true; }
            else
            {
                ImGui.SameLine();
                if (ImGui.SmallButton(this.FarmingLabel("Remove order"))) { s.TradeOrders.RemoveAt(i--); changed = true; }
            }
            ImGui.PopID();
        }
        if (s.ArchivedTradeOrders.Count > 0 && ImGui.CollapsingHeader($"Archived shopping entries ({s.ArchivedTradeOrders.Count})"))
        {
            for (var i = 0; i < s.ArchivedTradeOrders.Count; i++)
            {
                var archived = s.ArchivedTradeOrders[i]; ImGui.PushID($"archived{i}");
                ImGui.TextWrapped(this.farmingShopCatalog.TryGetValue(archived.ItemId, out var archivedItem) ? archivedItem.Name : $"Item {archived.ItemId}");
                ImGui.BeginDisabled(s.TradeOrders.Any(o => o.ItemId == archived.ItemId));
                var restore = ImGui.SmallButton("Restore to shopping list"); ImGui.EndDisabled();
                if (restore && FarmingComparisonPolicies.RestoreOrder(s.TradeOrders, s.ArchivedTradeOrders, i)) { i--; changed = true; }
                else { ImGui.SameLine(); if (ImGui.SmallButton("Delete archived entry")) { s.ArchivedTradeOrders.RemoveAt(i--); changed = true; } }
                ImGui.PopID();
            }
        }
        ImGui.TextWrapped("Add items using the searchable catalogue above. Orders are purchased from top to bottom; a stock target of 0 means keep buying.");
        ImGui.TextWrapped(this.FarmingText("Trading needs a shopping list and either automatic vendors or a saved vendor. Stock depends on Shared FATE unlocks. Purchases use Bicolor Gemstones only and respect bag space, stack size and spending limits."));
        if (changed) this.configuration.Save();
    }
}
