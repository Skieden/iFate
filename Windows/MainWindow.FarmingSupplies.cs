using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using iFate.Services;
using Lumina.Excel.Sheets;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private DateTime farmingSupplyRetryAfter;
    private int farmingRepairAttempts;

    private unsafe bool TickFarmingSupplies()
    {
        if (DateTime.UtcNow < this.farmingSupplyRetryAfter) return false;
        var settings = this.configuration.FarmingRun;
        var inventory = InventoryManager.Instance();
        var player = this.objectTable.LocalPlayer;
        if (inventory == null || player is null) return false;
        if (this.TryBeginGreensRestock()) return true;
        if (settings.RepairEnabled)
        {
            var equipped = inventory->GetInventoryContainer(InventoryType.EquippedItems);
            if (equipped != null && equipped->IsLoaded)
            {
                var lowest = 30000;
                for (var slot = 0; slot < equipped->Size; slot++)
                { var item = equipped->GetInventorySlot(slot); if (item != null && item->ItemId != 0) lowest = Math.Min(lowest, item->Condition); }
                if (lowest <= Math.Clamp(settings.RepairAtPercent, 1, 99) * 300)
                {
                    if (this.IsMountedOrMounting()) { this.TryDismount(); this.farmingActionAfter = DateTime.UtcNow.AddSeconds(2); return true; }
                    if (settings.RepairMode == FarmingRepairMode.NpcOnly || this.farmingRepairAttempts++ >= 3)
                    {
                        if (settings.RepairMode != FarmingRepairMode.SelfOnly && this.FarmingRepairMender() is { } mender) { this.BeginFarmingTrip(mender, true); return true; }
                        this.PauseFarmingRun(); this.farmingRunStatus = "Self-repair could not complete. Check crafting levels and Dark Matter, or save a repair mender."; return true;
                    }
                    var repair = RepairManager.Instance();
                    if (repair != null) repair->RepairEquipped(false);
                    this.farmingSupplyRetryAfter = DateTime.UtcNow.AddSeconds(5);
                    this.farmingActionAfter = this.farmingSupplyRetryAfter;
                    return true;
                }
                this.farmingRepairAttempts = 0;
            }
        }
        foreach (var itemId in new[] { settings.FoodItemId, settings.MedicineItemId }.Concat(settings.ExtraConsumables).Distinct())
        {
            if (itemId == 0) continue;
            var row = this.dataManager.GetExcelSheet<Item>().GetRowOrDefault(itemId);
            if (!row.HasValue || row.Value.ItemAction.RowId == 0) continue;
            // Only explicitly selected food/medicine can be used. Never consume arbitrary configured inventory items.
            var action = row.Value.ItemAction.Value;
            var statusId = (uint)action.Data[0];
            if (statusId is not (48 or 49) || player.StatusList.Any(s => s.StatusId == statusId && s.RemainingTime > Math.Max(0, settings.RefreshBuffSeconds))) continue;
            if (row.Value.ItemUICategory.RowId is not (44 or 45 or 46) || action.Data[0] != statusId) continue;
            var hq = settings.PreferHqConsumables && inventory->GetInventoryItemCount(itemId, true, false, false) > 0;
            if (!hq && inventory->GetInventoryItemCount(itemId, false, false, false) <= 0) continue;
            if (this.IsMountedOrMounting()) { this.TryDismount(); this.farmingActionAfter = DateTime.UtcNow.AddSeconds(2); return true; }
            var manager = ActionManager.Instance();
            if (manager == null) continue;
            var useId = hq ? itemId + 1000000u : itemId;
            if (manager->GetActionStatus(ActionType.Item, useId) != 0) continue;
            if (manager->UseAction(ActionType.Item, useId, 0xE0000000, 65535))
            { this.farmingSupplyRetryAfter = DateTime.UtcNow.AddSeconds(5); this.farmingActionAfter = this.farmingSupplyRetryAfter; return true; }
        }
        return false;
    }

    private void DrawFarmingRunSettings(bool showActions = true)
    {
        var s = this.configuration.FarmingRun ??= new();
        this.DrawFarmingProfiles();
        this.DrawInventoryMaintenance();
        if (showActions && ImGui.CollapsingHeader(this.FarmingLabel("Appearance"))) this.DrawFarmingAppearanceSettings();
        ImGui.TextWrapped(this.farmingRunStatus);
        ImGui.BeginDisabled(this.farmingRun is not null);
        this.DrawFarmingGreensSettings();
        ImGui.EndDisabled();
        this.DrawFarmingReactionRules();
        if (showActions && this.farmingRun is null)
        { if (ImGui.Button(this.FarmingLabel("Start farming run"))) this.StartFarmingRun(); }
        else if (showActions && this.farmingRun is not null)
        {
            if (ImGui.Button(this.farmingRun.IsPaused ? "Resume run" : "Pause run"))
            { if (this.farmingRun.IsPaused) this.ResumeFarmingRun(); else this.PauseFarmingRun(); }
            ImGui.SameLine(); if (ImGui.Button(this.FarmingLabel("Finish current FATE"))) this.farmingRun.StopAfterCurrent = true;
            ImGui.SameLine(); if (ImGui.Button(this.FarmingLabel("Stop run"))) this.FinishFarmingRun("Stopped by user", false);
        }
        ImGui.Separator();
        var changed = false;
        // Freeze the plan during a run so edits cannot silently change purchases or stopping conditions.
        ImGui.BeginDisabled(this.farmingRun is not null);
        this.DrawFarmingAutomaticGoals();
        var count = s.FateLimit; if (ImGui.InputInt(this.FarmingLabel("Stop after FATEs (0 = unlimited)"), ref count)) { s.FateLimit = Math.Max(0, count); changed = true; }
        var minutes = s.MinuteLimit; if (ImGui.InputInt(this.FarmingLabel("Stop after minutes (0 = unlimited)"), ref minutes)) { s.MinuteLimit = Math.Max(0, minutes); changed = true; }
        var levels = s.LevelsToGain; if (ImGui.InputInt(this.FarmingLabel("Levels to gain (0 = unlimited)"), ref levels)) { s.LevelsToGain = Math.Clamp(levels, 0, 100); changed = true; }
        var gems = (int)s.GemstoneBalanceTarget; if (ImGui.InputInt(this.FarmingLabel("Gemstone balance goal (0 = none)"), ref gems)) { s.GemstoneBalanceTarget = (uint)Math.Clamp(gems, 0, 1500); changed = true; }
        var item = (int)s.ItemGoalId; if (ImGui.InputInt(this.FarmingLabel("Inventory goal item ID"), ref item)) { s.ItemGoalId = (uint)Math.Max(0, item); changed = true; }
        var quantity = s.ItemGoalQuantity; if (ImGui.InputInt(this.FarmingLabel("Inventory goal quantity"), ref quantity)) { s.ItemGoalQuantity = Math.Max(0, quantity); changed = true; }
        ImGui.TextWrapped(this.FarmingText("Inventory goals support relic drops, medals and other items. The target is your current carried quantity."));
        var campaigns = s.FinishTrackedCampaigns;
        if (ImGui.Checkbox(this.FarmingLabel("Stop when tracked campaign goals are complete"), ref campaigns)) { s.FinishTrackedCampaigns = campaigns; changed = true; }
        ImGui.TextWrapped(this.FarmingText("Campaign goals use iFate's tracked progress. Sync your Shared FATE window before starting a Shared FATE goal."));
        var finish = (int)s.FinishAction; if (ImGui.Combo(this.FarmingLabel("When finished"), ref finish, this.FarmingChoices("Stop\0Return home\0Request logout\0Return to inn (Lifestream)\0Close game\0"))) { s.FinishAction = (FarmingFinishAction)finish; changed = true; }
        var commands = s.PostRunCommands; if (ImGui.InputTextMultiline(this.FarmingLabel("Commands after successful run (one per line)"), ref commands, 4000, new System.Numerics.Vector2(-1, 80))) { s.PostRunCommands = commands; changed = true; }
        if (ImGui.CollapsingHeader(this.FarmingLabel("FATE filters")))
        {
            this.DrawFarmingSelectionSettings();
            var seconds = s.MinimumSecondsLeft; if (ImGui.InputInt(this.FarmingLabel("Minimum seconds left"), ref seconds)) { s.MinimumSecondsLeft = Math.Max(0, seconds); changed = true; }
            var progress = s.MaximumProgress; if (ImGui.SliderInt(this.FarmingLabel("Maximum progress %"), ref progress, 0, 100)) { s.MaximumProgress = progress; changed = true; }
            var min = s.MinimumLevel; if (ImGui.SliderInt(this.FarmingLabel("Minimum FATE level"), ref min, 0, 100)) { s.MinimumLevel = min; changed = true; }
            var max = s.MaximumLevel; if (ImGui.SliderInt(this.FarmingLabel("Maximum FATE level"), ref max, 1, 100)) { s.MaximumLevel = max; changed = true; }
            if (ImGui.BeginCombo(this.FarmingLabel("Exclude a current FATE"), "Choose FATE"))
            {
                foreach (var live in this.fateTable.Where(f => f is not null))
                    if (ImGui.Selectable($"{live.Name}##exclude{live.FateId}") && !s.BlacklistedFates.Contains(live.FateId)) { s.BlacklistedFates.Add(live.FateId); changed = true; }
                ImGui.EndCombo();
            }
            for (var i = 0; i < s.BlacklistedFates.Count; i++)
            {
                var id = s.BlacklistedFates[i];
                var name = this.dataManager.GetExcelSheet<Fate>().GetRowOrDefault(id)?.Name.ToString() ?? $"FATE {id}";
                if (ImGui.SmallButton($"Allow {name}##allow{id}")) { s.BlacklistedFates.RemoveAt(i--); changed = true; }
            }
        }
        if (ImGui.CollapsingHeader(this.FarmingLabel("Zone rotation")))
        {
            var swap = s.SwapZonesWhenEmpty;
            if (ResponsiveCheckbox(this.FarmingLabel("Change zones when no eligible FATEs remain"), ref swap)) { s.SwapZonesWhenEmpty = swap; changed = true; }
            this.DrawFarmingTravelSettings(ref changed);
            ImGui.TextWrapped(this.FarmingLabel("Wait in empty zone (seconds, 0 = immediately)")); ImGui.SetNextItemWidth(-1);
            var wait = s.EmptyZoneSeconds; if (ImGui.InputInt("##emptyZoneWait", ref wait)) { s.EmptyZoneSeconds = Math.Clamp(wait, 0, 300); changed = true; }
            var perZone = s.FatesPerZone; if (ImGui.InputInt(this.FarmingLabel("FATEs per visit (0 = until empty)"), ref perZone)) { s.FatesPerZone = Math.Max(0, perZone); changed = true; }
            var twist = s.KeepTwistOfFate; if (ImGui.Checkbox(this.FarmingLabel("Stay in zone while Twist of Fate is active"), ref twist)) { s.KeepTwistOfFate = twist; changed = true; }
            var economy = s.EconomyTravel; if (ImGui.Checkbox(this.FarmingLabel("Travel within zones instead of teleporting"), ref economy)) { s.EconomyTravel = economy; changed = true; }
            for (var i = 0; i < s.Zones.Count; i++)
            {
                ImGui.PushID($"zoneorder{i}");
                var zoneName = this.dataManager.GetExcelSheet<TerritoryType>().GetRowOrDefault(s.Zones[i])?.PlaceName.Value.Name.ToString() ?? $"Zone {s.Zones[i]}";
                ImGui.TextUnformatted($"{i + 1}. {zoneName}"); ImGui.SameLine();
                if (ImGui.SmallButton(this.FarmingLabel("Up")) && i > 0) { (s.Zones[i], s.Zones[i - 1]) = (s.Zones[i - 1], s.Zones[i]); changed = true; }
                ImGui.SameLine(); if (ImGui.SmallButton(this.FarmingLabel("Down")) && i + 1 < s.Zones.Count) { (s.Zones[i], s.Zones[i + 1]) = (s.Zones[i + 1], s.Zones[i]); changed = true; }
                ImGui.PopID();
            }
            ImGui.TextWrapped(this.FarmingText("Select zones with unlocked aetherytes. With none selected, farming stays in your current zone."));
            foreach (var group in this.aetheryteList.Where(a => !a.IsApartment && !a.IsSharedHouse && a.SubIndex == 0).GroupBy(a => a.TerritoryId).OrderBy(a => a.Key))
            {
                var zone = (uint)group.Key;
                var name = this.dataManager.GetExcelSheet<TerritoryType>().GetRowOrDefault(zone)?.PlaceName.Value.Name.ToString() ?? $"Zone {zone}";
                var selected = s.Zones.Contains(zone);
                if (ImGui.Checkbox($"{name}##runzone{zone}", ref selected)) { if (selected) s.Zones.Add(zone); else s.Zones.Remove(zone); changed = true; }
            }
        }
        if (ImGui.CollapsingHeader(this.FarmingLabel("Gearset queue")))
        {
            for (var i = 0; i < s.Gearsets.Count; i++)
            {
                ImGui.PushID(i); var entry = s.Gearsets[i]; var gearset = entry.Number; var cap = entry.LevelCap;
                if (ImGui.InputInt(this.FarmingLabel("Gearset"), ref gearset)) { entry.Number = Math.Clamp(gearset, 1, 100); changed = true; }
                if (ImGui.SliderInt(this.FarmingLabel("Level cap"), ref cap, 1, 100)) { entry.LevelCap = cap; changed = true; }
                if (ImGui.SmallButton(this.FarmingLabel("Remove"))) { s.Gearsets.RemoveAt(i--); changed = true; }
                ImGui.PopID();
            }
            if (ImGui.Button(this.FarmingLabel("Add gearset")) && s.Gearsets.Count < 30) { s.Gearsets.Add(new()); changed = true; }
        }
        if (ImGui.CollapsingHeader(this.FarmingLabel("Food, medicine and repair")))
        {
            ImGui.TextWrapped(this.FarmingText("Consumables are tried in order; items sharing the same buff are alternatives. Only selected, carried food and medicine are used."));
            var food = s.FoodItemId; if (this.DrawFarmingConsumablePicker("Food", 48, ref food)) { s.FoodItemId = food; changed = true; }
            var medicine = s.MedicineItemId; if (this.DrawFarmingConsumablePicker("Medicine", 49, ref medicine)) { s.MedicineItemId = medicine; changed = true; }
            for (var i = 0; i < s.ExtraConsumables.Count; i++)
            {
                ImGui.PushID($"extraconsume{i}"); var extra = s.ExtraConsumables[i];
                if (this.DrawFarmingConsumablePicker("Additional food", 48, ref extra) || this.DrawFarmingConsumablePicker("Additional medicine", 49, ref extra)) { s.ExtraConsumables[i] = extra; changed = true; }
                if (ImGui.SmallButton(this.FarmingLabel("Remove consumable"))) { s.ExtraConsumables.RemoveAt(i--); changed = true; } ImGui.PopID();
            }
            if (s.ExtraConsumables.Count < 20 && ImGui.Button(this.FarmingLabel("Add fallback consumable"))) { s.ExtraConsumables.Add(0); changed = true; }
            var hq = s.PreferHqConsumables; if (ImGui.Checkbox(this.FarmingLabel("Prefer HQ consumables"), ref hq)) { s.PreferHqConsumables = hq; changed = true; }
            var refresh = s.RefreshBuffSeconds; if (ImGui.InputInt(this.FarmingLabel("Refresh buffs below seconds"), ref refresh)) { s.RefreshBuffSeconds = Math.Clamp(refresh, 0, 300); changed = true; }
            var repair = s.RepairEnabled; if (ImGui.Checkbox(this.FarmingLabel("Self-repair between FATEs"), ref repair)) { s.RepairEnabled = repair; changed = true; }
            var condition = s.RepairAtPercent; if (ImGui.SliderInt(this.FarmingLabel("Repair below condition %"), ref condition, 1, 99)) { s.RepairAtPercent = condition; changed = true; }
            ImGui.TextWrapped(this.FarmingText("Self-repair uses your crafting levels and Dark Matter. If it cannot complete, the run pauses."));
        }
        if (ImGui.CollapsingHeader(this.FarmingLabel("Gemstone trading and mender fallback"))) this.DrawFarmingVendors();
        if (ImGui.CollapsingHeader(this.FarmingLabel("Breaks and saved idle spots"))) this.DrawFarmingBreakSettings();
        if (ImGui.CollapsingHeader(this.FarmingLabel("BossMod movement and chocobo"))) this.DrawFarmingBossModSettings();
        if (ImGui.CollapsingHeader(this.FarmingLabel("Chocobo Companion"))) this.DrawChocoboCompanionSettings();
        if (ImGui.CollapsingHeader(this.FarmingLabel("Party invites and staff alerts"))) this.DrawFarmingAlertSettings();
        if (ImGui.CollapsingHeader(this.FarmingLabel("Collection, recovery and pulling"))) this.DrawFarmingRuntimeSettings();
        ImGui.EndDisabled();
        if (changed) this.configuration.Save();
        if (ImGui.CollapsingHeader(this.FarmingLabel("Run history")))
            foreach (var run in s.History.Take(20)) ImGui.TextUnformatted($"{run.EndedUtc.ToLocalTime():g} | {run.Fates} FATEs | {TimeSpan.FromSeconds(run.ActiveSeconds):hh\\:mm\\:ss} | {run.Result}");
    }
    private DateTime farmingConsumablesUpdated;
    private readonly List<(uint Id, string Name, uint Status)> farmingConsumables = [];

    private unsafe bool DrawFarmingConsumablePicker(string label, uint status, ref uint selected)
    {
        if (DateTime.UtcNow - this.farmingConsumablesUpdated > TimeSpan.FromSeconds(3))
        {
            this.farmingConsumablesUpdated = DateTime.UtcNow;
            this.farmingConsumables.Clear();
            var inventory = InventoryManager.Instance();
            var ids = new HashSet<uint>();
            if (inventory != null)
                foreach (var type in new[] { InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4 })
                {
                    var bag = inventory->GetInventoryContainer(type);
                    if (bag == null || !bag->IsLoaded) continue;
                    for (var slot = 0; slot < bag->Size; slot++) { var entry = bag->GetInventorySlot(slot); if (entry != null && entry->ItemId != 0) ids.Add(entry->ItemId); }
                }
            foreach (var id in ids)
            {
                var item = this.dataManager.GetExcelSheet<Item>().GetRowOrDefault(id);
                if (!item.HasValue || item.Value.ItemUICategory.RowId is not (44 or 45 or 46)) continue;
                var action = item.Value.ItemAction.ValueNullable;
                if (action.HasValue && action.Value.Data[0] is 48 or 49)
                    this.farmingConsumables.Add((id, item.Value.Name.ToString(), action.Value.Data[0]));
            }
            this.farmingConsumables.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
        }
        var current = selected == 0 ? "Off" : this.dataManager.GetExcelSheet<Item>().GetRowOrDefault(selected)?.Name.ToString() ?? "Unavailable item";
        var changed = false;
        if (ImGui.BeginCombo(label, current))
        {
            if (ImGui.Selectable(this.FarmingLabel("Off"), selected == 0)) { selected = 0; changed = true; }
            foreach (var item in this.farmingConsumables.Where(item => item.Status == status))
                if (ImGui.Selectable($"{item.Name}##consume{item.Id}", selected == item.Id)) { selected = item.Id; changed = true; }
            ImGui.EndCombo();
        }
        return changed;
    }

}
