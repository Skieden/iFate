using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Component.GUI;
using iFate.Services;
using Lumina.Excel.Sheets;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private uint farmingGreensGilBefore;
    private uint farmingGreensGilCost;

    private bool TryBeginGreensRestock()
    {
        var settings = this.configuration.FarmingRun;
        if (!settings.RestockGreens || !settings.SummonChocobo || this.clientState.TerritoryType is 1252 or 1346
            || ClientInterop.GetInventoryItemCount(FarmingExpansionPolicy.GreensItemId) >= Math.Clamp(settings.GreensRestockBelow, 1, 98)) return false;
        if (!this.EnumerateAetheryteHints(this.clientState.TerritoryType).Any() || !this.EnumerateAetheryteHints(129).Any())
        { this.PauseFarmingRun(); this.farmingRunStatus = "Greens restock needs unlocked Limsa and return aetherytes."; return true; }
        this.BeginFarmingTrip(new() { BaseId = 1001787, Name = "Bango Zango", Zone = 129, X = -62.1f, Y = 18f, Z = 9.4f }, false);
        this.farmingTripGreens = true;
        return true;
    }

    private unsafe void TickFarmingGreensPurchase(AtkUnitBase* addon)
    {
        var owned = ClientInterop.GetInventoryItemCount(FarmingExpansionPolicy.GreensItemId);
        if (this.farmingPurchaseItem != 0)
        {
            var inventoryNow = InventoryManager.Instance();
            if (owned >= this.farmingPurchaseBefore + this.farmingPurchaseQuantity && inventoryNow != null
                && inventoryNow->GetGil() <= this.farmingGreensGilBefore - this.farmingGreensGilCost)
            { addon->Close(true); this.farmingPurchaseItem = 0; this.CompleteFarmingTrip(); return; }
            var confirm = this.gameGui.GetAddonByName("SelectYesno", 1);
            if (!this.farmingTripConfirmed && confirm != nint.Zero && AddonInterop.IsAddonFullyLoadedAndReady(confirm))
            {
                var itemName = this.dataManager.GetExcelSheet<Item>().GetRow(FarmingExpansionPolicy.GreensItemId).Name.ToString();
                if (!string.IsNullOrWhiteSpace(itemName) && AddonInterop.ReadYesNoPrompt(confirm)?.Contains(itemName, StringComparison.OrdinalIgnoreCase) == true)
                { AddonInterop.FireCallbackInt(confirm, 0); this.farmingTripConfirmed = true; }
            }
            if (DateTime.UtcNow - this.farmingPurchaseAt > TimeSpan.FromSeconds(10))
            { addon->Close(true); this.CancelFarmingTrip(); this.PauseFarmingRun(); this.farmingRunStatus = "Greens purchase was not confirmed; run paused."; }
            return;
        }
        if (addon->AtkValues == null || addon->AtkValuesCount <= 441) return;
        var count = addon->AtkValues[2].UInt;
        if (count > 100 || 441L + count > addon->AtkValuesCount) return;
        for (var index = 0; index < count; index++)
        {
            if (addon->AtkValues[441 + index].UInt != FarmingExpansionPolicy.GreensItemId) continue;
            var item = this.dataManager.GetExcelSheet<Item>().GetRow(FarmingExpansionPolicy.GreensItemId);
            var capacity = this.LimitFarmingPurchaseToInventory(new(item.RowId, item.Name.ToString(), 0, [], false, item.StackSize), 99);
            var inventory = InventoryManager.Instance();
            if (inventory == null) return;
            var settings = this.configuration.FarmingRun;
            var quantity = FarmingExpansionPolicy.GreensQuantity(owned, settings.GreensStockTarget,
                inventory->GetGil(), (uint)Math.Max(0, settings.GreensGilReserve), addon->AtkValues[75 + index].UInt, capacity);
            if (quantity <= 0)
            { addon->Close(true); this.CancelFarmingTrip(); this.PauseFarmingRun(); this.farmingRunStatus = "Greens restock blocked by stock target, gil reserve or bag space."; return; }
            var values = stackalloc AtkValue[3];
            for (var i = 0; i < 3; i++) values[i].Type = AtkValueType.Int;
            values[0].Int = 0; values[1].Int = index; values[2].Int = quantity;
            this.farmingPurchaseItem = item.RowId; this.farmingPurchaseBefore = owned;
            this.farmingPurchaseQuantity = quantity; this.farmingPurchaseAt = DateTime.UtcNow;
            this.farmingGreensGilBefore = inventory->GetGil();
            this.farmingGreensGilCost = addon->AtkValues[75 + index].UInt * (uint)quantity;
            this.farmingTripConfirmed = false;
            addon->FireCallback(3, values, true);
            return;
        }
        addon->Close(true); this.CancelFarmingTrip(); this.PauseFarmingRun();
        this.farmingRunStatus = "The open shop does not sell Gysahl Greens.";
    }

    private void DrawFarmingGreensSettings()
    {
        var settings = this.configuration.FarmingRun;
        if (!ImGui.CollapsingHeader("Chocobo supplies")) return;
        var changed = false; var enabled = settings.RestockGreens;
        if (ImGui.Checkbox("Restock Gysahl Greens at Bango Zango", ref enabled)) { settings.RestockGreens = enabled; changed = true; }
        var below = settings.GreensRestockBelow;
        if (ImGui.SliderInt("Restock below", ref below, 1, 98)) { settings.GreensRestockBelow = below; changed = true; }
        var target = settings.GreensStockTarget;
        if (ImGui.SliderInt("Greens stock target", ref target, Math.Clamp(settings.GreensRestockBelow + 1, 2, 99), 99)) { settings.GreensStockTarget = target; changed = true; }
        var reserve = settings.GreensGilReserve;
        if (ImGui.InputInt("Keep gil reserve", ref reserve)) { settings.GreensGilReserve = Math.Max(0, reserve); changed = true; }
        ImGui.TextWrapped("Requires chocobo summoning. Travels to Limsa, buys only Greens, then returns. Purchases are confirmed from inventory.");
        if (changed) { settings.GreensStockTarget = Math.Max(settings.GreensStockTarget, settings.GreensRestockBelow + 1); this.configuration.Save(); }
    }
}
