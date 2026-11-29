using System.Numerics;
using Dalamud.Bindings.ImGui;
using Lumina.Excel.Sheets;
using iFate.Services;
namespace iFate.Windows;

public sealed partial class MainWindow
{
    private uint zoneMapTerritory;
    private string zoneMapSearch = "";
    private float zoneMapZoom = 1;
    private Vector2 zoneMapPan;
    private bool zoneMapLabels = true;
    private bool zoneMapSightings = true;
    private string? zoneMapSelectedKey;
    private (uint Id, string Name, uint Map)[]? zoneMapZones;
    private long zoneMapDrawFrames;
    private bool zoneMapTextureReady;
    private DateTime zoneMapPathRefresh;
    private List<Vector3> zoneMapPath = [];

    private bool overviewMiniMapReady;
    private long overviewMiniMapFrames;

    private void DrawOverviewMiniMap(bool hasLiveData)
    {
        this.overviewMiniMapFrames++;
        this.overviewMiniMapReady = false;
        ImGui.TextColored(this.DashboardAccent, "ZONE MAP");
        var edge = Math.Clamp(ImGui.GetContentRegionAvail().X, 1, 260 * Math.Max(1, ImGui.GetFontSize() / 13));
        var min = ImGui.GetCursorScreenPos(); var max = min + new Vector2(edge);
        var clicked = ImGui.InvisibleButton("##overviewMiniMap", new Vector2(edge));
        var hovered = ImGui.IsItemHovered();
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, max, DashboardColor(this.DashboardSurface), 6);
        if (hasLiveData)
        {
            var territory = this.dataManager.GetExcelSheet<TerritoryType>()!.GetRow(this.clientState.TerritoryType);
            var map = territory.Map.Value;
            if (territory.Map.RowId != 0 && this.TryGetGameMapTextureWrap(territory.RowId, map.RowId, out var texture))
            {
                this.overviewMiniMapReady = true;
                draw.PushClipRect(min, max, true);
                try
                {
                    draw.AddImage(texture.Handle, min, max, Vector2.Zero, Vector2.One, DashboardColor(Vector4.One));
                    Vector2 Project(Vector3 p) => min + ZoneMapProjection.WorldToUv(p, map.SizeFactor, map.OffsetX, map.OffsetY) * edge;
                    if (this.objectTable.LocalPlayer is { } player)
                    {
                        var point = Project(player.Position);
                        if (DateTime.UtcNow >= this.zoneMapPathRefresh)
                        {
                            this.zoneMapPathRefresh = DateTime.UtcNow.AddMilliseconds(500);
                            this.zoneMapPath = this.MovementAutomation.activeRoute?.TerritoryTypeRowId == territory.RowId
                                ? this.MovementAutomation.movementIpc.ListWaypoints().ToList() : [];
                        }
                        if (this.MovementAutomation.activeRoute?.TerritoryTypeRowId == territory.RowId)
                            foreach (var waypoint in this.zoneMapPath)
                            { var next = Project(waypoint); draw.AddLine(point, next, 0xFFFFD060, 2); point = next; }
                        draw.AddCircleFilled(Project(player.Position), 4, 0xFFFFD060);
                        draw.AddCircle(Project(player.Position), 5, 0xFF202020);
                    }
                    this.DrawOccultMapMarkers(territory.RowId, Project, hovered, false);
                    foreach (var fate in this.cachedAllFates.Where(f => f.TerritoryTypeRowId == territory.RowId))
                    {
                        var point = Project(fate.Position);
                        draw.AddCircleFilled(point, 4, fate.HasBonus ? 0xFF40D8FFu : 0xFFFF70CBu);
                        draw.AddCircle(point, 5, 0xFF202020);
                        if (hovered && Vector2.Distance(ImGui.GetIO().MousePos, point) < 8)
                            ImGui.SetTooltip($"{fate.Name}\n{fate.TimeRemainingLabel} | {fate.ProgressLabel}\nClick to open full zone map");
                    }
                }
                finally { draw.PopClipRect(); }
            }
        }
        if (!this.overviewMiniMapReady) draw.AddText(min + new Vector2(8), 0xFFFFFFFF, hasLiveData ? "Loading map..." : "Log in for map");
        if (clicked) { this.zoneMapTerritory = this.clientState.TerritoryType; this.SetWorkspacePage("Zone map"); }
    }

    private void DrawZoneMap()
    {
        this.zoneMapDrawFrames++;
        this.zoneMapZones ??= this.dataManager.GetExcelSheet<TerritoryType>()!
            .Where(t => t.Map.RowId != 0 && !string.IsNullOrWhiteSpace(t.PlaceName.Value.Name.ToString()))
            .Select(t => (t.RowId, t.PlaceName.Value.Name.ToString(), t.Map.RowId))
            .OrderBy(t => t.Item2).ThenBy(t => t.Item1).ToArray();
        if (this.zoneMapTerritory == 0) this.zoneMapTerritory = this.clientState.TerritoryType;
        var zone = this.zoneMapZones.FirstOrDefault(z => z.Id == this.zoneMapTerritory);
        if (zone.Id == 0 && this.zoneMapZones.Length > 0) { zone = this.zoneMapZones[0]; this.zoneMapTerritory = zone.Id; }
        ImGui.SetNextItemWidth(Math.Min(320, ImGui.GetContentRegionAvail().X));
        if (ImGui.BeginCombo("Zone##zoneMap", zone.Name ?? "Choose zone"))
        {
            ImGui.InputTextWithHint("##zoneSearch", "Search zones", ref this.zoneMapSearch, 100);
            foreach (var candidate in this.zoneMapZones.Where(z => z.Name.Contains(this.zoneMapSearch, StringComparison.OrdinalIgnoreCase)))
                if (ImGui.Selectable($"{candidate.Name}##{candidate.Id}", candidate.Id == zone.Id))
                { this.zoneMapTerritory = candidate.Id; this.zoneMapZoom = 1; this.zoneMapPan = Vector2.Zero; this.zoneMapSelectedKey = null; }
            ImGui.EndCombo();
        }
        if (ImGui.SmallButton("Current zone")) { this.zoneMapTerritory = this.clientState.TerritoryType; this.zoneMapZoom = 1; this.zoneMapPan = Vector2.Zero; }
        ImGui.SameLine(); if (ImGui.SmallButton("Fit map")) { this.zoneMapZoom = 1; this.zoneMapPan = Vector2.Zero; }
        ImGui.Checkbox("Labels", ref this.zoneMapLabels); ImGui.SameLine(); ImGui.Checkbox("Sightings", ref this.zoneMapSightings);
        ImGui.TextWrapped("Purple: live | Gold: bonus | Grey: past sighting | Green square: encounter | Cyan: player/path. Wheel: zoom; drag: pan; click a FATE: select.");
        var selected = this.cachedAllFates.FirstOrDefault(f => f.Key == this.zoneMapSelectedKey && f.TerritoryTypeRowId == zone.Id);
        if (selected is not null)
        {
            ImGui.TextWrapped($"{selected.Name} | {selected.ProgressLabel} | {selected.TimeRemainingLabel}");
            if (ImGui.SmallButton("Route to selected FATE")) this.ActivateQuickFate(selected.Key, true);
            ImGui.SameLine(); if (ImGui.SmallButton("Open game map")) this.OpenFateOnMap(selected);
        }
        else ImGui.TextWrapped("Select a live FATE marker to route. Only the current zone has local live data.");
        var size = new Vector2(Math.Max(100, ImGui.GetContentRegionAvail().X), Math.Max(220, ImGui.GetContentRegionAvail().Y - 8));
        var min = ImGui.GetCursorScreenPos(); var max = min + size;
        ImGui.InvisibleButton("##zoneMapCanvas", size);
        var hovered = ImGui.IsItemHovered(); var io = ImGui.GetIO();
        if (hovered && io.MouseWheel != 0)
        {
            var old = this.zoneMapZoom; this.zoneMapZoom = Math.Clamp(old * MathF.Pow(1.2f, io.MouseWheel), 1, 5);
            this.zoneMapPan = (io.MousePos - min - size / 2 + this.zoneMapPan) * (this.zoneMapZoom / old) - (io.MousePos - min - size / 2);
        }
        if (hovered && ImGui.IsMouseDragging(ImGuiMouseButton.Left)) this.zoneMapPan -= io.MouseDelta;
        var map = this.dataManager.GetExcelSheet<Map>()!.GetRow(zone.Map);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, max, DashboardColor(this.DashboardSurface), 8);
        draw.PushClipRect(min, max, true);
        try
        {
            this.zoneMapTextureReady = this.TryGetGameMapTextureWrap(zone.Id, zone.Map, out var texture);
            if (!this.zoneMapTextureReady) { draw.AddText(min + new Vector2(16), 0xFFFFFFFF, "Loading game map texture..."); return; }
            var edge = Math.Min(size.X, size.Y) * this.zoneMapZoom;
            this.zoneMapPan = Vector2.Clamp(this.zoneMapPan, new Vector2(-edge / 2), new Vector2(edge / 2));
            var imageMin = min + size / 2 - new Vector2(edge / 2) - this.zoneMapPan;
            draw.AddImage(texture.Handle, imageMin, imageMin + new Vector2(edge), Vector2.Zero, Vector2.One, DashboardColor(Vector4.One));
            Vector2 Project(Vector3 p) => imageMin + ZoneMapProjection.WorldToUv(p, map.SizeFactor, map.OffsetX, map.OffsetY) * edge;
            const uint cyan = 0xFFFFD060;
            if (this.clientState.TerritoryType == zone.Id && this.objectTable.LocalPlayer is { } player)
            {
                if (DateTime.UtcNow >= this.zoneMapPathRefresh)
                {
                    this.zoneMapPathRefresh = DateTime.UtcNow.AddMilliseconds(500);
                    this.zoneMapPath = this.MovementAutomation.activeRoute?.TerritoryTypeRowId == zone.Id
                        ? this.MovementAutomation.movementIpc.ListWaypoints() : [];
                }
                var previous = Project(player.Position);
                foreach (var waypoint in this.zoneMapPath) { var point = Project(waypoint); draw.AddLine(previous, point, 0xFF181818, 5); draw.AddLine(previous, point, cyan, 2); previous = point; }
                draw.AddCircleFilled(Project(player.Position), 6, cyan);
                draw.AddCircle(Project(player.Position), 8, 0xFF202020, 0, 2);
            }
            var live = this.clientState.IsLoggedIn && this.clientState.TerritoryType == zone.Id
                ? this.cachedAllFates.Where(f => f.TerritoryTypeRowId == zone.Id).ToArray() : [];
            if (this.zoneMapSightings)
                foreach (var sighting in this.configuration.SightingsInbox.Where(s => s.TerritoryTypeRowId == zone.Id && !live.Any(f => f.Key == s.Key)))
                {
                    var point = Project(new Vector3(sighting.PositionX, 0, sighting.PositionZ));
                    draw.AddCircle(point, 6, 0xFF909090, 0, 2);
                    if (hovered && Vector2.Distance(io.MousePos, point) < 10) ImGui.SetTooltip($"{sighting.Name}\nPast sighting | {sighting.LastSeenUtc.ToLocalTime():g}\nLive status unknown");
                }
            this.DrawOccultMapMarkers(zone.Id, Project, hovered, this.zoneMapLabels);
            foreach (var fate in live)
            {
                var point = Project(fate.Position); var color = fate.HasBonus ? 0xFF40D8FFu : 0xFFFF70CBu;
                draw.AddCircleFilled(point, 8, color); draw.AddCircle(point, fate.Key == this.zoneMapSelectedKey ? 12 : 9, 0xFF202020, 0, 2);
                if (this.zoneMapLabels)
                {
                    var label = $"{fate.Name}\n{fate.TimeRemainingLabel} | {fate.ProgressLabel}";
                    var labelMin = point + new Vector2(12, -8); var labelSize = ImGui.CalcTextSize(label);
                    draw.AddRectFilled(labelMin - new Vector2(3), labelMin + labelSize + new Vector2(3), 0xD0202020, 4);
                    draw.AddText(labelMin, 0xFFFFFFFF, label);
                }
                if (hovered && Vector2.Distance(io.MousePos, point) < 12)
                {
                    ImGui.SetTooltip($"{fate.Name}\n{fate.LevelText} | {fate.StateLabel}\n{fate.TimeRemainingLabel} | {fate.ProgressLabel}\nClick to select");
                    if (ImGui.IsMouseReleased(ImGuiMouseButton.Left) && ImGui.GetMouseDragDelta(ImGuiMouseButton.Left).LengthSquared() < 16) this.zoneMapSelectedKey = fate.Key;
                }
            }
        }
        finally { draw.PopClipRect(); }
    }
}
