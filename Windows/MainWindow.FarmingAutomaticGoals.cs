using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using iFate.Services;
using Lumina.Excel.Sheets;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private FarmingRankProgress? farmingRanks;
    private List<uint> farmingAutomaticZones = [];
    private string farmingAutomaticDetail = "";
    private bool farmingAutomaticReady = true;
    private bool farmingAutomaticComplete;
    private FarmingYokai? farmingYokai;
    private DateTime farmingAutomaticWaitingSince;
    private int farmingYokaiAttempts;
    private readonly Dictionary<uint, uint> farmingCabinetRows = [];
    internal void BindFarmingRanks(FarmingRankProgress ranks) { this.farmingRanks = ranks; ranks.Changed += this.OnZoneRankChanged; }

    private List<uint> OrderedFarmingZones(IEnumerable<uint> available)
    {
        var zones = available.Distinct().Where(zone => this.EnumerateAetheryteHints(zone).Any()).ToList();
        var preferred = this.configuration.FarmingRun.Zones;
        return preferred.Count == 0 ? zones : preferred.Where(zones.Contains).Distinct().ToList();
    }

    private unsafe void RefreshFarmingAutomaticPlan()
    {
        var settings = this.configuration.FarmingRun;
        var goal = settings.AutomaticGoal;
        this.farmingAutomaticReady = true;
        this.farmingAutomaticComplete = false;
        this.farmingAutomaticDetail = "";
        this.farmingYokai = null;
        if (goal.Length == 0) { this.farmingAutomaticZones = settings.Zones.Distinct().ToList(); return; }
        if (goal == "shared")
        {
            var selected = this.OrderedFarmingZones(FarmingCatalog.RankAchievements.Keys);
            if (this.farmingRanks?.Available != true || selected.Count == 0)
            { this.BlockFarmingAutomaticPlan("Shared FATE progress is unavailable, or no selected rank zone is unlocked."); return; }
            this.farmingRanks.Request(this.playerState.ContentId, selected);
            var unknown = selected.Any(zone => !this.farmingRanks.TryGet(zone, out _, out _));
            if (unknown) { this.BlockFarmingAutomaticPlan("Waiting for confirmed Shared FATE achievement progress."); return; }
            this.farmingAutomaticZones = selected.Where(zone => this.farmingRanks.TryGet(zone, out var current, out var maximum) && current < maximum).ToList();
            this.farmingAutomaticComplete = this.farmingAutomaticZones.Count == 0;
            this.farmingAutomaticDetail = string.Join(" | ", selected.Select(zone => { this.farmingRanks.TryGet(zone, out var c, out var m); return $"{this.GetZoneName(zone)}: {c}/{m}"; }));
            return;
        }
        var relic = FarmingCatalog.Relics.FirstOrDefault(relic => relic.Id == goal);
        if (relic is not null)
        {
            if (relic.Gate == "QuestAccepted" && (QuestManager.Instance() == null || !QuestManager.Instance()->IsQuestAccepted(relic.QuestId)))
            { this.BlockFarmingAutomaticPlan($"Accept the required relic quest before farming {relic.Name}."); return; }
            if (relic.Gate == "ZenithEquipped" && !this.FarmingZenithEquipped())
            { this.BlockFarmingAutomaticPlan("Equip a Zenith relic weapon before farming Atma."); return; }
            var pending = relic.Drops.Where(drop => ClientInterop.GetInventoryItemCount(drop.ItemId) < drop.PerWeapon * Math.Clamp(settings.RelicWeaponCount, 1, 20)).ToList();
            this.farmingAutomaticComplete = pending.Count == 0;
            this.farmingAutomaticZones = this.OrderedFarmingZones(pending.SelectMany(drop => drop.Zones));
            this.farmingAutomaticDetail = string.Join(" | ", relic.Drops.Select(drop => $"{this.FarmingItemName(drop.ItemId)}: {ClientInterop.GetInventoryItemCount(drop.ItemId)}/{drop.PerWeapon * Math.Clamp(settings.RelicWeaponCount, 1, 20)}"));
            if (!this.farmingAutomaticComplete && this.farmingAutomaticZones.Count == 0) this.BlockFarmingAutomaticPlan("No selected, unlocked zone drops the remaining relic items.");
            return;
        }
        if (goal == "yokai")
        {
            var ui = UIState.Instance();
            if (ui == null) { this.BlockFarmingAutomaticPlan("Waiting for character unlock data."); return; }
            var owned = FarmingCatalog.Yokai.Where(entry => ui->IsCompanionUnlocked(entry.MinionId) && !settings.SkipYokaiMinions.Contains(entry.MinionId)).ToList();
            var pending = owned.Where(entry => (!settings.SkipOwnedYokaiWeapons || !this.FarmingOwnsYokaiWeapon(entry.WeaponId))
                && ClientInterop.GetInventoryItemCount(entry.MedalId) < Math.Clamp(settings.YokaiMedalTarget, 1, 999)).ToList();
            if (owned.Count == 0) { this.BlockFarmingAutomaticPlan("No eligible, unlocked Yo-kai minion is selected."); return; }
            this.farmingAutomaticComplete = pending.Count == 0;
            var selected = pending.Select(entry => (Entry: entry, Zones: this.OrderedFarmingZones(entry.Zones))).FirstOrDefault(entry => entry.Zones.Count > 0);
            this.farmingYokai = selected.Entry;
            this.farmingAutomaticZones = selected.Zones ?? [];
            this.farmingAutomaticDetail = $"{owned.Count - pending.Count}/{owned.Count} Yo-kai targets complete";
            if (!this.farmingAutomaticComplete && this.farmingYokai is null) this.BlockFarmingAutomaticPlan("No selected, unlocked zone matches a remaining Yo-kai target.");
            return;
        }
        this.BlockFarmingAutomaticPlan("The selected automatic goal is not recognised.");
    }

    private void BlockFarmingAutomaticPlan(string detail)
    { this.farmingAutomaticReady = false; this.farmingAutomaticZones = []; this.farmingAutomaticDetail = detail; }

    private string FarmingItemName(uint id) => this.dataManager.GetExcelSheet<Item>().GetRowOrDefault(id)?.Name.ToString() ?? $"Item {id}";

    private unsafe bool FarmingOwnsYokaiWeapon(uint id)
    {
        if (ClientInterop.GetInventoryItemCount(id) > 0) return true;
        var ui = UIState.Instance();
        if (ui == null || !ui->Cabinet.IsCabinetLoaded()) return false;
        if (this.farmingCabinetRows.Count == 0)
            foreach (var row in this.dataManager.GetExcelSheet<Lumina.Excel.Sheets.Cabinet>()) this.farmingCabinetRows[row.Item.RowId] = row.RowId;
        return this.farmingCabinetRows.TryGetValue(id, out var cabinet) && ui->Cabinet.IsItemInCabinet(cabinet);
    }

    private unsafe bool FarmingZenithEquipped()
    {
        var row = this.dataManager.GetExcelSheet<RelicItem>().GetRowOrDefault(1);
        var inventory = InventoryManager.Instance();
        if (!row.HasValue || inventory == null) return false;
        var relic = row.Value;
        var ids = new HashSet<uint> { relic.GladiatorItem.RowId, relic.PugilistItem.RowId, relic.MarauderItem.RowId, relic.LancerItem.RowId, relic.ArcherItem.RowId, relic.ConjurerItem.RowId, relic.ThaumaturgeItem.RowId, relic.ArcanistSMNItem.RowId, relic.ArcanistSCHItem.RowId, relic.ShieldItem.RowId, relic.RogueItem.RowId };
        var equipment = inventory->GetInventoryContainer(InventoryType.EquippedItems);
        return equipment != null && equipment->IsLoaded && ((equipment->GetInventorySlot(0) != null && ids.Contains(equipment->GetInventorySlot(0)->ItemId)) || (equipment->GetInventorySlot(1) != null && ids.Contains(equipment->GetInventorySlot(1)->ItemId)));
    }

    private unsafe bool TickFarmingYokaiPreparation()
    {
        if (this.farmingYokai is not { } target || this.HasAnyActiveAutomationSession()) return false;
        if (this.IsMountedOrMounting()) { this.TryDismount(); this.farmingActionAfter = DateTime.UtcNow.AddSeconds(2); return true; }
        var inventory = InventoryManager.Instance();
        if (inventory == null || this.objectTable.LocalPlayer is null) return true;
        if (this.configuration.FarmingRun.EquipYokaiWatch)
        {
            var equipped = inventory->GetInventoryContainer(InventoryType.EquippedItems);
            if (equipped == null || !equipped->IsLoaded || equipped->Size <= 10) return true;
            var wrist = equipped->GetInventorySlot(10);
            if (wrist == null) return true;
            if (wrist->ItemId != 15222)
            {
                foreach (var type in new[] { InventoryType.ArmoryWrist, InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4 })
                {
                    var bag = inventory->GetInventoryContainer(type); if (bag == null || !bag->IsLoaded) continue;
                    for (var i = 0; i < bag->Size; i++)
                    {
                        var slot = bag->GetInventorySlot(i);
                        if (slot == null || slot->ItemId != 15222) continue;
                        inventory->MoveItemSlot(type, (ushort)i, InventoryType.EquippedItems, 10, true);
                        this.farmingActionAfter = DateTime.UtcNow.AddSeconds(3);
                        return true;
                    }
                }
                this.PauseFarmingRun(); this.farmingRunStatus = "Yo-kai Watch was not found in inventory or armoury."; return true;
            }
        }
        var character = (Character*)this.objectTable.LocalPlayer.Address;
        if (character == null) return true;
        if (character->CompanionData.CompanionObject != null && character->CompanionData.CompanionObject->BaseId == target.MinionId)
        { this.farmingYokaiAttempts = 0; return false; }
        if (this.condition[ConditionFlag.UsingFashionAccessory]) { GameMain.ExecuteCommand(110); this.farmingActionAfter = DateTime.UtcNow.AddSeconds(2); return true; }
        if (this.farmingYokaiAttempts++ >= 5)
        { this.PauseFarmingRun(); this.farmingRunStatus = "Yo-kai minion could not be summoned; run paused."; return true; }
        ClientInterop.UseAction(ActionType.Companion, target.MinionId);
        this.farmingActionAfter = DateTime.UtcNow.AddSeconds(3);
        return true;
    }

    private void DrawFarmingAutomaticGoals(bool compact = false)
    {
        var s = this.configuration.FarmingRun;
        var goals = new List<(string Id, string Name)> { ("", "Custom farming plan"), ("shared", "Max Shared FATE ranks"), ("yokai", "Yo-kai Legendary Medals") };
        goals.AddRange(FarmingCatalog.Relics.Select(goal => (goal.Id, goal.Name)));
        if (ImGui.BeginCombo(compact ? "##dashboardGoal" : this.FarmingLabel("Farming goal"), goals.FirstOrDefault(goal => goal.Id == s.AutomaticGoal).Name ?? "Custom farming plan"))
        {
            foreach (var goal in goals) if (ImGui.Selectable(goal.Name, goal.Id == s.AutomaticGoal)) { s.AutomaticGoal = goal.Id; this.configuration.Save(); }
            ImGui.EndCombo();
        }
        if (FarmingCatalog.Relics.Any(goal => goal.Id == s.AutomaticGoal))
        { var weapons = s.RelicWeaponCount; if (ImGui.SliderInt(this.FarmingLabel("Relic weapons to collect for"), ref weapons, 1, 20)) { s.RelicWeaponCount = weapons; this.configuration.Save(); } }
        if (s.AutomaticGoal == "yokai" && (!compact || ImGui.CollapsingHeader("Yo-kai options")))
        {
            var medals = s.YokaiMedalTarget; if (ImGui.InputInt(this.FarmingLabel("Legendary Medals per minion"), ref medals)) { s.YokaiMedalTarget = Math.Clamp(medals, 1, 999); this.configuration.Save(); }
            var skip = s.SkipOwnedYokaiWeapons; if (ImGui.Checkbox(this.FarmingLabel("Skip weapons already owned or in the Armoire"), ref skip)) { s.SkipOwnedYokaiWeapons = skip; this.configuration.Save(); }
            var watch = s.EquipYokaiWatch; if (ImGui.Checkbox(this.FarmingLabel("Equip Yo-kai Watch automatically"), ref watch)) { s.EquipYokaiWatch = watch; this.configuration.Save(); }
            foreach (var entry in FarmingCatalog.Yokai)
            {
                var name = this.dataManager.GetExcelSheet<Lumina.Excel.Sheets.Companion>().GetRowOrDefault(entry.MinionId)?.Singular.ToString() ?? $"Minion {entry.MinionId}";
                var enabled = !s.SkipYokaiMinions.Contains(entry.MinionId);
                if (ImGui.Checkbox($"{name}##yokai{entry.MinionId}", ref enabled)) { if (enabled) s.SkipYokaiMinions.Remove(entry.MinionId); else s.SkipYokaiMinions.Add(entry.MinionId); this.configuration.Save(); }
            }
        }
        if (!compact && s.AutomaticGoal.Length > 0) ImGui.TextWrapped(this.FarmingText("Drop zones are planned automatically. Selecting zones below restricts the plan to those zones. Required quests, equipment and minions are checked before farming."));
        if (!compact && this.farmingAutomaticDetail.Length > 0) ImGui.TextWrapped(this.farmingAutomaticDetail);
    }
}


