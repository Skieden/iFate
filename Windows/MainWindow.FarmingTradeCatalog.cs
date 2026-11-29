using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using iFate.Services;
using Lumina.Excel.Sheets;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private sealed record FarmingShopItem(uint ItemId, string Name, uint Cost, uint[] Shops, bool Unique, uint StackSize);
    private readonly Dictionary<uint, FarmingShopItem> farmingShopCatalog = [];
    private readonly Dictionary<uint, HashSet<uint>> farmingShopsByNpc = [];
    private bool farmingShopCatalogLoaded;
    private string farmingShopSearch = "";
    private uint farmingTradeSpent;
    private int farmingTradePurchased;
    private readonly HashSet<uint> farmingVisitedTradeVendors = [];
    private int farmingVendorMenuIndex;
    private int farmingVendorMenuCount;

    private void LoadFarmingShopCatalog()
    {
        if (this.farmingShopCatalogLoaded) return;
        var entries = new Dictionary<uint, (string Name, uint Cost, HashSet<uint> Shops, bool Unique, uint Stack)>();
        foreach (var shop in this.dataManager.GetExcelSheet<SpecialShop>())
            foreach (var entry in shop.Item)
            {
                var cost = entry.ItemCosts.Where(c => c.ItemCost.RowId == BicolorGemstoneItemId).Select(c => c.CurrencyCost).FirstOrDefault();
                if (cost == 0 || entry.ItemCosts.Any(c => c.CurrencyCost > 0 && c.ItemCost.RowId != BicolorGemstoneItemId)) continue;
                foreach (var receive in entry.ReceiveItems)
                {
                    var id = receive.Item.RowId;
                    if (id == 0) continue;
                    var item = receive.Item.Value;
                    if (!entries.TryGetValue(id, out var value)) value = (item.Name.ToString(), cost, [], item.IsUnique || this.unlockState.IsItemUnlockable(item), Math.Max(1, item.StackSize));
                    value.Shops.Add(shop.RowId); entries[id] = value;
                }
            }
        foreach (var (id, value) in entries) this.farmingShopCatalog[id] = new(id, value.Name, value.Cost, value.Shops.ToArray(), value.Unique, value.Stack);
        var fallback = new Dictionary<uint, uint> { [1027998] = 1769957, [1027538] = 1769958, [1027385] = 1769959, [1027497] = 1769960, [1027892] = 1769961, [1027665] = 1769962, [1027709] = 1769963, [1027766] = 1769964 };
        foreach (var npc in FarmingCatalog.Vendors)
        {
            var shops = new HashSet<uint>();
            var row = this.dataManager.GetExcelSheet<FateShop>().GetRowOrDefault(npc.BaseId);
            if (row.HasValue) foreach (var shop in row.Value.SpecialShop) if (shop.RowId != 0) shops.Add(shop.RowId);
            if (shops.Count == 0 && fallback.TryGetValue(npc.BaseId, out var id)) shops.Add(id);
            this.farmingShopsByNpc[npc.BaseId] = shops;
        }
        this.farmingShopCatalogLoaded = true;
    }

    private string FarmingSellerLabel(FarmingShopItem item)
    {
        var sellers=FarmingCatalog.Vendors.Where(v => this.farmingShopsByNpc.TryGetValue(v.BaseId,out var shops) && item.Shops.Any(shops.Contains))
            .Select(v => $"{v.Name} ({this.GetZoneName(v.Zone)})").Distinct().ToArray();
        return sellers.Length==0 ? "No supported automatic vendor; save a matching vendor manually." : string.Join(", ",sellers);
    }

    private int FarmingTradeNeed(FarmingTradeOrder order)
    {
        this.LoadFarmingShopCatalog();
        var owned = ClientInterop.GetInventoryItemCount(order.ItemId);
        if (this.farmingShopCatalog.TryGetValue(order.ItemId, out var item) && item.Unique)
        {
            var row = this.dataManager.GetExcelSheet<Item>().GetRowOrDefault(order.ItemId);
            return owned > 0 || (row.HasValue && this.unlockState.IsItemUnlocked(row.Value)) ? 0 : 1;
        }
        return order.ItemId == 0 ? 0 : order.TargetQuantity <= 0 ? int.MaxValue : Math.Max(0, order.TargetQuantity - owned);
    }

    private FarmingNpc? FindAutomaticFarmingVendor(uint? exclude = null)
    {
        this.LoadFarmingShopCatalog();
        var settings = this.configuration.FarmingRun;
        foreach (var order in settings.TradeOrders)
        {
            if (this.FarmingTradeNeed(order) <= 0 || !this.farmingShopCatalog.TryGetValue(order.ItemId, out var item)) continue;
            if (FarmingTradePolicy.PurchaseQuantity(this.GetBicolorGemstoneCount(), item.Cost, this.FarmingTradeNeed(order), settings, this.farmingTradeSpent, this.farmingTradePurchased) <= 0) continue;
            var vendor = FarmingCatalog.Vendors.Where(v => v.BaseId != exclude && !this.farmingVisitedTradeVendors.Contains(v.BaseId)
                    && this.EnumerateAetheryteHints(v.Zone).Any() && this.farmingShopsByNpc.TryGetValue(v.BaseId, out var shops) && item.Shops.Any(shops.Contains))
                .OrderByDescending(v => v.Zone == this.clientState.TerritoryType).ThenByDescending(v => v.IsHub).FirstOrDefault();
            if (vendor is not null) return new() { BaseId = vendor.BaseId, Name = vendor.Name, Zone = vendor.Zone, X = vendor.X, Y = vendor.Y, Z = vendor.Z };
        }
        return null;
    }

    private unsafe FarmingNpc? FarmingRepairMender()
    {
        var s = this.configuration.FarmingRun;
        if (s.RepairNpc is not null || !s.AutomaticGcMender) return s.RepairNpc;
        var player = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState.Instance();
        if (player == null) return null;
        return (int)player->GrandCompany switch
        {
            1 => new() { Name = "Maelstrom Mender", BaseId = 1003251, Zone = 128, X = 17.715698f, Y = 40.200005f, Z = 3.9520264f },
            2 => new() { Name = "Twin Adder Mender", BaseId = 1000394, Zone = 132, X = 24.826416f, Y = -8, Z = 93.18677f },
            3 => new() { Name = "Flame Mender", BaseId = 1004416, Zone = 130, X = 32.85266f, Y = 6.999999f, Z = -81.31531f },
            _ => null,
        };
    }

    private bool ContinueAutomaticTradeTrip()
    {
        if (!this.configuration.FarmingRun.AutomaticVendor) return false;
        if (this.farmingTripNpc is { } old) this.farmingVisitedTradeVendors.Add(old.BaseId);
        var next = this.FindAutomaticFarmingVendor();
        if (next is null) return false;
        this.farmingTripNpc = next;
        this.farmingTripDeadline = DateTime.UtcNow.AddMinutes(4);
        this.farmingVendorMenuIndex = this.farmingVendorMenuCount = 0;
        this.farmingTripActionAfter = DateTime.UtcNow.AddSeconds(2);
        this.farmingRunStatus = $"Continuing shopping list at {next.Name}.";
        return true;
    }

    private void DrawFarmingTradeCatalog(bool includeRepair = true)
    {
        this.LoadFarmingShopCatalog();
        var s = this.configuration.FarmingRun;
        var changed = false;
        var automatic = s.AutomaticVendor; if (ImGui.Checkbox(this.FarmingLabel("Choose gemstone vendors automatically"), ref automatic)) { s.AutomaticVendor = automatic; changed = true; }
        var mode = (int)s.SpendMode; if (ImGui.Combo(this.FarmingLabel("Spending mode"), ref mode, this.FarmingChoices("Shopping-list targets\0Spend all available\0Spend a gemstone budget\0Buy a quantity per trip\0"))) { s.SpendMode = (FarmingSpendMode)mode; changed = true; }
        var budget = s.SpendBudget; if (ImGui.InputInt(this.FarmingLabel("Gemstone budget per trip"), ref budget)) { s.SpendBudget = Math.Max(0, budget); changed = true; }
        var quantity = s.BuyQuantity; if (ImGui.InputInt(this.FarmingLabel("Quantity per trip"), ref quantity)) { s.BuyQuantity = Math.Clamp(quantity, 1, 9999); changed = true; }
        var reserve = s.KeepGemstoneReserve; if (ImGui.SliderInt(this.FarmingLabel("Keep gemstone reserve"), ref reserve, 0, 1500)) { s.KeepGemstoneReserve = reserve; changed = true; }
        var stop = s.StopAfterTrading; if (ImGui.Checkbox(this.FarmingLabel("Stop after trading instead of resuming"), ref stop)) { s.StopAfterTrading = stop; changed = true; }
        ImGui.InputText(this.FarmingLabel("Search gemstone catalogue"), ref this.farmingShopSearch, 120);
        if (ImGui.BeginCombo(this.FarmingLabel("Add catalogue item"), "Choose item"))
        {
            foreach (var item in this.farmingShopCatalog.Values.Where(item => item.Name.Contains(this.farmingShopSearch, StringComparison.OrdinalIgnoreCase)).OrderBy(item => item.Cost).ThenBy(item => item.Name).Take(300))
            {
                var alreadyListed=s.TradeOrders.Any(o => o.ItemId==item.ItemId);
                if (ImGui.Selectable($"{item.Name} ({item.Cost} gems){(alreadyListed ? " - listed" : "")}##catalogue{item.ItemId}",alreadyListed))
                { if (!alreadyListed && s.TradeOrders.Count<30) { s.TradeOrders.RemoveAll(o => o.ItemId == 0); s.TradeOrders.Add(new() { ItemId = item.ItemId, TargetQuantity = item.Unique ? 1 : 0 }); changed = true; } }
                if(ImGui.IsItemHovered()) ImGui.SetTooltip($"{this.FarmingSellerLabel(item)}\nStock requires the appropriate Shared FATE rank. Maximum stack: {item.StackSize}.");
            }
            ImGui.EndCombo();
        }
        if (includeRepair)
        {
        var repairMode = (int)s.RepairMode; if (ImGui.Combo(this.FarmingLabel("Repair policy"), ref repairMode, this.FarmingChoices("Self, then mender\0Self only\0Mender only\0"))) { s.RepairMode = (FarmingRepairMode)repairMode; changed = true; }
        var gc = s.AutomaticGcMender; if (ImGui.Checkbox(this.FarmingLabel("Use Grand Company mender when no custom mender is saved"), ref gc)) { s.AutomaticGcMender = gc; changed = true; }
        }
        ImGui.TextWrapped(this.FarmingText("A shopping-list target of 0 means keep buying while the spending mode allows it. Already owned or learned collectibles are skipped."));
        if (changed) this.configuration.Save();
    }
}
