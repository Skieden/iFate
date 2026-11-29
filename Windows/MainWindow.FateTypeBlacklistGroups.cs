using Dalamud.Bindings.ImGui;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private int blacklistTypeScope;
    private uint blacklistTypeTerritory;
    private void DrawFateTypeBlacklistGroups()
    {
        var s = this.configuration.FarmingRun;
        ImGui.Combo("Objective blacklist scope", ref this.blacklistTypeScope,
            "All zones\0A Realm Reborn\0Heavensward\0Stormblood\0Shadowbringers\0Endwalker\0Dawntrail\0Specific zone\0");
        if (this.blacklistTypeScope == 7)
        {
            if (this.blacklistTypeTerritory == 0) this.blacklistTypeTerritory = this.clientState.TerritoryType;
            this.RefreshFarmingDashboardZones();
            if (ImGui.BeginCombo("Blacklist zone", this.GetZoneName(this.blacklistTypeTerritory) ?? "Choose zone"))
            {
                foreach (var zone in this.farmingDashboardZones)
                    if (ImGui.Selectable(zone.Name, zone.Id == this.blacklistTypeTerritory)) this.blacklistTypeTerritory = zone.Id;
                ImGui.EndCombo();
            }
        }
        var scope = this.blacklistTypeScope == 7 ? FateBlacklistScope.Territory : FateBlacklistScope.Expansion;
        var id = this.blacklistTypeScope == 7 ? this.blacklistTypeTerritory : (uint)Math.Max(0, this.blacklistTypeScope - 1);
        var group = s.TypeBlacklistGroups.FirstOrDefault(g => g.Scope == scope && g.Id == id);
        foreach (var type in Enum.GetValues<FateBehaviorType>())
        {
            var types = this.blacklistTypeScope == 0 ? s.ExcludedTypes : group?.Types;
            var excluded = types?.Contains((int)type) == true;
            if (!ImGui.Checkbox($"Exclude {type}", ref excluded)) continue;
            if (this.blacklistTypeScope != 0 && group is null)
            {
                if (scope == FateBlacklistScope.Territory && id == 0) continue;
                group = new() { Scope = scope, Id = id }; s.TypeBlacklistGroups.Add(group);
            }
            types = this.blacklistTypeScope == 0 ? s.ExcludedTypes : group!.Types;
            if (excluded) { if (!types.Contains((int)type)) types.Add((int)type); } else types.RemoveAll(t => t == (int)type);
            s.TypeBlacklistGroups.RemoveAll(g => g.Types.Count == 0);
            if (group?.Types.Count == 0) group = null;
            this.configuration.Save();
        }
        ImGui.TextWrapped("All-zone, expansion and zone exclusions combine. Clearing one scope does not clear another scope.");
    }
}
