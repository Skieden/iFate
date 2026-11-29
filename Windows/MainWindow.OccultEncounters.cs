using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private sealed record OccultEncounter(ushort Id, string Name, string State, Vector3 Position, uint SecondsLeft, byte Progress, byte Participants, byte Capacity);
    private readonly List<OccultEncounter> occultEncounters = [];
    private DateTime occultRefreshAfter;
    private string occultReaderStatus = "Enter Occult Crescent to read local encounters.";

    private unsafe void RefreshOccultEncounters()
    {
        if (DateTime.UtcNow < this.occultRefreshAfter) return;
        this.occultRefreshAfter = DateTime.UtcNow.AddSeconds(1);
        this.occultEncounters.Clear();
        if (!this.clientState.IsLoggedIn || this.clientState.TerritoryType is not (1252 or 1346)
            || this.condition[ConditionFlag.BetweenAreas] || this.condition[ConditionFlag.BetweenAreas51])
        { this.occultReaderStatus = "Live encounters are available inside Occult Crescent only."; return; }
        var container = DynamicEventContainer.GetInstance();
        if (container == null) { this.occultReaderStatus = "The client encounter container is unavailable."; return; }
        foreach (ref var entry in container->Events)
        {
            if (entry.State == DynamicEventState.Inactive || entry.DynamicEventId == 0) continue;
            var marker = entry.MapMarker;
            if (marker.TerritoryTypeId != 0 && marker.TerritoryTypeId != this.clientState.TerritoryType) continue;
            var p = marker.Position;
            if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z) || p == Vector3.Zero) continue;
            this.occultEncounters.Add(new(entry.DynamicEventId, entry.Name.ToString(), entry.State.ToString(),
                p, entry.SecondsLeft, entry.Progress, entry.Participants, entry.MaxParticipants));
        }
        this.occultReaderStatus = $"{this.occultEncounters.Count} active encounters. Read from this instance's client state.";
    }

    private void DrawOccultMapMarkers(uint territory, Func<Vector3, Vector2> project, bool hovered, bool labels)
    {
        if (territory != this.clientState.TerritoryType || territory is not (1252 or 1346)) return;
        this.RefreshOccultEncounters();
        var draw = ImGui.GetWindowDrawList();
        foreach (var encounter in this.occultEncounters)
        {
            var point = project(encounter.Position);
            draw.AddRectFilled(point - new Vector2(5), point + new Vector2(5), 0xFF70EFA0, 2);
            draw.AddRect(point - new Vector2(6), point + new Vector2(6), 0xFF202020, 2);
            if (labels) draw.AddText(point + new Vector2(10, -5), 0xFFFFFFFF, $"{encounter.Name} | {encounter.State} | {encounter.SecondsLeft}s");
            if (hovered && Vector2.Distance(ImGui.GetIO().MousePos, point) < 10)
                ImGui.SetTooltip($"{encounter.Name}\n{encounter.State} | {encounter.SecondsLeft}s remaining | {encounter.Progress}%\nSee Occult encounters to route");
        }
    }

    private void DrawOccultEncounters()
    {
        this.RefreshOccultEncounters();
        this.DrawOccultAssistance();
        ImGui.TextWrapped(this.occultReaderStatus);
        ImGui.TextWrapped("Registration, warm-up and battle states are shown separately. Timers are the client's remaining seconds; no respawn times are estimated. Routes take you to the encounter marker; registration and entry remain manual.");
        foreach (var encounter in this.occultEncounters)
        {
            ImGui.PushID(encounter.Id);
            ImGui.TextUnformatted(encounter.Name);
            ImGui.TextUnformatted($"{encounter.State} | {encounter.SecondsLeft / 60}:{encounter.SecondsLeft % 60:00} remaining | {encounter.Progress}% | {encounter.Participants}/{encounter.Capacity} players");
            var busy = this.condition[ConditionFlag.InCombat] || this.condition[ConditionFlag.Casting] || this.farmingRun is not null;
            ImGui.BeginDisabled(busy);
            if (ImGui.Button("Route to encounter"))
                this.StartRouteToPosition($"occult:{encounter.Id}", this.clientState.TerritoryType, encounter.Position, encounter.Name);
            ImGui.EndDisabled();
            ImGui.Separator(); ImGui.PopID();
        }
        if (ImGui.Button("Show current zone map")) { this.zoneMapTerritory = this.clientState.TerritoryType; this.SetWorkspacePage("Zone map"); }
    }
}
