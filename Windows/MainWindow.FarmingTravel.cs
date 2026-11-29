using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using iFate.Services;
using Lumina.Excel.Sheets;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private readonly HashSet<int> farmingVisitedInstances = [];
    private readonly HashSet<uint> farmingExhaustedZones = [];
    private readonly HashSet<uint> farmingVisitedWorlds = [];
    private DateTime farmingTravelCooldown;
    private DateTime farmingTravelDeadline;
    private int farmingTravelInstance;
    private bool farmingInstanceRequested;
    private uint farmingTravelWorld;
    private uint farmingTravelReturnZone;
    private bool FarmingTravelPending => this.farmingTravelInstance != 0 || this.farmingTravelWorld != 0;

    private void CancelFarmingTravel()
    {
        if (this.FarmingTravelPending) this.MovementAutomation.movementIpc.AbortLifestream();
        this.farmingTravelInstance = 0; this.farmingTravelWorld = 0;
    }

    private void ResetFarmingTravel()
    {
        this.CancelFarmingTravel();
        this.farmingVisitedInstances.Clear(); this.farmingExhaustedZones.Clear(); this.farmingVisitedWorlds.Clear();
        this.farmingTravelCooldown = DateTime.MinValue;
    }

    private bool TickFarmingTravel(DateTime now)
    {
        if (!this.FarmingTravelPending) return false;
        if (now > this.farmingTravelDeadline)
        { this.CancelFarmingTravel(); this.PauseFarmingRun(); this.farmingRunStatus = "Travel was not confirmed before its timeout; run paused."; return true; }
        var ipc = this.MovementAutomation.movementIpc;
        if (ipc.IsLifestreamBusy() || this.objectTable.LocalPlayer is null
            || this.condition[ConditionFlag.BetweenAreas] || this.condition[ConditionFlag.BetweenAreas51]) return true;
        if (this.farmingTravelInstance != 0)
        {
            if (!ipc.TryGetInstances(out var current, out _)) return true;
            if (current != this.farmingTravelInstance)
            {
                if (!this.farmingInstanceRequested && now >= this.farmingActionAfter)
                {
                    this.farmingInstanceRequested = ipc.TryChangeInstance(this.farmingTravelInstance);
                    this.farmingActionAfter = now.AddSeconds(5);
                }
                return true;
            }
            this.farmingVisitedInstances.Add(current); this.farmingTravelInstance = 0;
        }
        if (this.farmingTravelWorld != 0)
        {
            if (this.objectTable.LocalPlayer.CurrentWorld.RowId != this.farmingTravelWorld) return true;
            if (this.clientState.TerritoryType != this.farmingTravelReturnZone)
            {
                if (now < this.farmingActionAfter) return true;
                var hint = this.EnumerateAetheryteHints(this.farmingTravelReturnZone).OrderBy(h => h.GilCost).FirstOrDefault();
                if (hint is null)
                { this.CancelFarmingTravel(); this.PauseFarmingRun(); this.farmingRunStatus = "World arrived, but the farming zone has no unlocked return aetheryte."; return true; }
                this.TryTeleportToAetheryte(hint); this.farmingActionAfter = now.AddSeconds(20); return true;
            }
            this.farmingVisitedWorlds.Add(this.farmingTravelWorld); this.farmingTravelWorld = 0;
            this.farmingExhaustedZones.Clear(); this.farmingVisitedInstances.Clear();
        }
        this.farmingZoneEmptySince = null; this.farmingActionAfter = now.AddSeconds(5);
        this.farmingRunStatus = "Travel confirmed; refreshing local FATEs.";
        return true;
    }

    private bool TryFarmingInstanceRotation(DateTime now)
    {
        var settings = this.configuration.FarmingRun;
        if (!settings.RotateInstances) return false;
        var ipc = this.MovementAutomation.movementIpc;
        if (!ipc.TryGetInstances(out var current, out var count)) return false;
        this.farmingVisitedInstances.Add(current);
        var next = FarmingExpansionPolicy.NextInstance(current, count, this.farmingVisitedInstances);
        if (next == 0) return false;
        if (now < this.farmingTravelCooldown)
        { this.farmingRunStatus = "Waiting for instance travel cooldown."; this.farmingActionAfter = now.AddSeconds(2); return true; }
        this.farmingInstanceRequested = ipc.TryChangeInstance(next);
        if (!this.farmingInstanceRequested)
        {
            var hint = this.EnumerateAetheryteHints(this.clientState.TerritoryType)
                .OrderBy(h => h.WorldDistance).FirstOrDefault();
            if (hint is null) return false;
            if (!this.IsAtRouteAetheryte(hint) && !this.TryTeleportToAetheryte(hint)) return false;
            this.farmingActionAfter = now.AddSeconds(20);
        }
        this.farmingTravelInstance = next; this.farmingTravelDeadline = now.AddMinutes(2);
        this.farmingTravelCooldown = now.AddSeconds(Math.Clamp(settings.TravelCooldownSeconds, 30, 3600));
        this.farmingRunStatus = $"Changing to instance {next}; waiting for confirmation.";
        return true;
    }

    private bool TryFarmingWorldRotation(DateTime now, IReadOnlyList<uint> zones)
    {
        var settings = this.configuration.FarmingRun;
        var player = this.objectTable.LocalPlayer;
        if (!settings.RotateWorlds || now < this.farmingTravelCooldown || player is null || zones.Count == 0
            || !zones.All(this.farmingExhaustedZones.Contains)) return false;
        this.farmingVisitedWorlds.Add(player.CurrentWorld.RowId);
        var dc = player.HomeWorld.Value.DataCenter.RowId;
        foreach (var id in settings.RotationWorlds.Distinct())
        {
            if (this.farmingVisitedWorlds.Contains(id)) continue;
            var world = this.dataManager.GetExcelSheet<World>().GetRowOrDefault(id);
            if (!world.HasValue || !world.Value.IsPublic || world.Value.DataCenter.RowId != dc) continue;
            if (!this.MovementAutomation.movementIpc.TryChangeWorld(id)) continue;
            this.farmingTravelWorld = id; this.farmingTravelReturnZone = this.clientState.TerritoryType;
            this.farmingTravelDeadline = now.AddMinutes(5);
            this.farmingTravelCooldown = now.AddSeconds(Math.Clamp(settings.TravelCooldownSeconds, 30, 3600));
            this.farmingRunStatus = $"Travelling to {world.Value.Name}; farming resumes after returning to this zone.";
            return true;
        }
        this.farmingVisitedWorlds.Clear(); this.farmingExhaustedZones.Clear();
        this.farmingTravelCooldown = now.AddSeconds(Math.Clamp(settings.TravelCooldownSeconds, 30, 3600));
        return false;
    }

    private void DrawFarmingTravelSettings(ref bool changed)
    {
        var settings = this.configuration.FarmingRun;
        var instances = settings.RotateInstances;
        if (ImGui.Checkbox("Try other instances before leaving an empty zone", ref instances)) { settings.RotateInstances = instances; changed = true; }
        var worlds = settings.RotateWorlds;
        if (ImGui.Checkbox("Rotate worlds after all selected zones are empty", ref worlds)) { settings.RotateWorlds = worlds; changed = true; }
        var cooldown = settings.TravelCooldownSeconds;
        if (ImGui.InputInt("Minimum seconds between instance/world trips", ref cooldown)) { settings.TravelCooldownSeconds = Math.Clamp(cooldown, 30, 3600); changed = true; }
        if (settings.RotateWorlds && this.objectTable.LocalPlayer is { } player)
        {
            var dc = player.HomeWorld.Value.DataCenter.RowId;
            foreach (var world in this.dataManager.GetExcelSheet<World>().Where(w => w.IsPublic && w.DataCenter.RowId == dc).OrderBy(w => w.Name.ToString()))
            {
                var selected = settings.RotationWorlds.Contains(world.RowId);
                if (ImGui.Checkbox($"{world.Name}##rotationworld{world.RowId}", ref selected))
                { if (selected) settings.RotationWorlds.Add(world.RowId); else settings.RotationWorlds.Remove(world.RowId); changed = true; }
            }
        }
        ImGui.TextWrapped("Requires Lifestream instance switching enabled and a known instance count. Uses an unlocked aetheryte if needed. World travel is restricted to selected worlds on your home data centre. Pending travel blocks new FATEs; stop/pause aborts the trip.");
    }
}
