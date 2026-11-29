using System.Numerics;
using Dalamud.Bindings.ImGui;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private FarmingBreakClock farmingBreak = new();
    private uint farmingBreakReturnZone;
    private uint farmingBreakDestination;
    private Vector3? farmingBreakSpot;
    private DateTime farmingBreakMoveAfter;
    private DateTime farmingBreakTravelDeadline;
    private DateTime? farmingBreakReturnDeadline;
    private bool farmingBreakRequested;
    private bool farmingBreakWander;
    private FarmingIdleSpot? previousFarmingBreakSpot;

    private void CancelFarmingBreak()
    {
        this.farmingBreakRequested = false;
        if (!this.farmingBreak.Active) return;
        var idle = this.farmingBreak.Finish(DateTime.UtcNow, this.farmingRun?.CompletedFates ?? 0);
        this.farmingRun?.ExcludeIdleTime(idle);
        this.StopMovementInternal(clearRoute: true);
    }

    private bool TickFarmingBreak(DateTime now)
    {
        if (this.farmingRun is not { } run) return false;
        var s = this.configuration.FarmingRun;
        if (!this.farmingBreak.Active)
        {
            if ((!this.farmingBreakRequested && !this.farmingBreak.Due(s, run.CompletedFates)) || this.FarmingBusy || this.farmingTripNpc is not null) return false;
            this.farmingBreakRequested = false;
            var activity = FarmingIdlePolicy.Activity(s);
            this.farmingBreakWander = activity == FarmingBreakActivity.WanderInCity;
            this.farmingBreakReturnZone = this.clientState.TerritoryType;
            this.farmingBreakDestination = this.farmingBreakReturnZone;
            this.farmingBreakSpot = null;
            this.farmingBreakReturnDeadline = null;
            var spots = activity == FarmingBreakActivity.SavedSpot
                ? s.IdleSpots.Where(p => p.Zone == this.clientState.TerritoryType || this.EnumerateAetheryteHints(p.Zone).Any()).ToArray() : [];
            if (spots.Length > 0)
            {
                var previous = this.previousFarmingBreakSpot is null ? -1 : Array.IndexOf(spots, this.previousFarmingBreakSpot);
                var spot = spots[FarmingIdlePolicy.PickSpot(spots.Length, previous, Random.Shared.Next(previous >= 0 && spots.Length > 1 ? spots.Length - 1 : spots.Length))];
                this.previousFarmingBreakSpot = spot;
                this.farmingBreakDestination = spot.Zone; this.farmingBreakSpot = new(spot.X, spot.Y, spot.Z);
            }
            else
            {
                var cities = s.BreakCities.Where(z => this.EnumerateAetheryteHints(z).Any()).Distinct().ToArray();
                if (cities.Length > 0) this.farmingBreakDestination = cities[Random.Shared.Next(cities.Length)];
            }
            var min = Math.Clamp(s.BreakMinimumMinutes, 1, 240); var max = Math.Clamp(s.BreakMaximumMinutes, min, 240);
            this.farmingBreak.Start(now, TimeSpan.FromMinutes(Random.Shared.Next(min, max + 1)));
            this.farmingBreakTravelDeadline = now.AddMinutes(3);
            this.farmingBreakMoveAfter = now;
            this.MovementAutomation.ForceStopAllCombatEngines();
        }
        this.farmingRunStatus = $"Scheduled break until {this.farmingBreak.EndsUtc!.Value.ToLocalTime():t}.";
        // Hold the minute limit at the start of the break until its elapsed time is excluded on return.
        if (now < this.farmingBreakMoveAfter) return true;
        if (now >= this.farmingBreak.EndsUtc || run.StopAfterCurrent)
        {
            this.StopMovementInternal(clearRoute: true);
            this.farmingBreakReturnDeadline ??= now.AddMinutes(3);
            if (this.clientState.TerritoryType != this.farmingBreakReturnZone && now < this.farmingBreakReturnDeadline)
            {
                var home = this.EnumerateAetheryteHints(this.farmingBreakReturnZone).OrderBy(h => h.GilCost).FirstOrDefault();
                if (home is not null && this.TryTeleportToAetheryte(home)) { this.farmingBreakMoveAfter = now.AddSeconds(20); return true; }
            }
            if (this.clientState.TerritoryType != this.farmingBreakReturnZone) { this.PauseFarmingRun(); this.farmingRunStatus = "Could not return from break; run paused."; return true; }
            run.ExcludeIdleTime(this.farmingBreak.Finish(now, run.CompletedFates));
            this.farmingActionAfter = now.AddSeconds(3);
            return true;
        }
        if (this.clientState.TerritoryType != this.farmingBreakDestination)
        {
            if (now > this.farmingBreakTravelDeadline) { this.PauseFarmingRun(); this.farmingRunStatus = "Break travel timed out; run paused."; return true; }
            var hint = this.EnumerateAetheryteHints(this.farmingBreakDestination).OrderBy(h => h.GilCost).FirstOrDefault();
            if (hint is not null && this.TryTeleportToAetheryte(hint)) this.farmingBreakMoveAfter = now.AddSeconds(20);
            return true;
        }
        var player = this.objectTable.LocalPlayer;
        if (player is null) return true;
        if (this.MovementAutomation.movementIpc.IsPathRunning() || this.MovementAutomation.movementIpc.IsSimpleMovePathfindInProgress()) return true;
        if (this.farmingBreakSpot is { } destination)
        {
            this.farmingBreakSpot = null;
            if (Vector3.Distance(player.Position, destination) > 2) this.MovementAutomation.movementIpc.PathfindAndMoveTo(destination, false);
        }
        else if (this.farmingBreakWander)
        {
            var angle = Random.Shared.NextDouble() * Math.Tau;
            var min = Math.Clamp(s.WanderMinimumMeters, 2, 100); var max = Math.Clamp(s.WanderMaximumMeters, min, 100);
            var radius = Random.Shared.Next(min, max + 1);
            var destination2 = player.Position + new Vector3((float)Math.Cos(angle) * radius, 0, (float)Math.Sin(angle) * radius);
            this.MovementAutomation.movementIpc.PathfindAndMoveTo(destination2, false);
        }
        var pauseMin = Math.Clamp(s.BreakPauseMinimumSeconds, 1, 120); var pauseMax = Math.Clamp(s.BreakPauseMaximumSeconds, pauseMin, 120);
        this.farmingBreakMoveAfter = now.AddSeconds(Random.Shared.Next(pauseMin, pauseMax + 1));
        return true;
    }

    private void DrawFarmingBreakSettings()
    {
        var s = this.configuration.FarmingRun;
        var changed = false;
        var activity = (int)FarmingIdlePolicy.Activity(s);
        ImGui.TextWrapped("Break activity"); ImGui.SetNextItemWidth(-1);
        if (ImGui.Combo("##breakActivity", ref activity, "Idle in selected city\0Wander in selected city\0Idle at saved spot\0"))
        { s.BreakActivity = (FarmingBreakActivity)activity; changed = true; }
        var enabled = s.ScheduledBreaks; if (ResponsiveCheckbox(this.FarmingLabel("Scheduled breaks between FATEs"), ref enabled)) { s.ScheduledBreaks = enabled; changed = true; }
        var count = s.FatesBeforeBreak; if (ResponsiveInputInt(this.FarmingLabel("FATEs between breaks"), ref count)) { s.FatesBeforeBreak = Math.Clamp(count, 1, 10000); changed = true; }
        var min = s.BreakMinimumMinutes; if (ResponsiveInputInt(this.FarmingLabel("Minimum break minutes"), ref min)) { s.BreakMinimumMinutes = Math.Clamp(min, 1, 240); changed = true; }
        var max = s.BreakMaximumMinutes; if (ResponsiveInputInt(this.FarmingLabel("Maximum break minutes"), ref max)) { s.BreakMaximumMinutes = Math.Clamp(max, s.BreakMinimumMinutes, 240); changed = true; }
        var distance = s.WanderMinimumMeters; if (ResponsiveSliderInt(this.FarmingLabel("Minimum wandering distance"), ref distance, 2, 100)) { s.WanderMinimumMeters = distance; changed = true; }
        distance = s.WanderMaximumMeters; if (ResponsiveSliderInt(this.FarmingLabel("Maximum wandering distance"), ref distance, Math.Clamp(s.WanderMinimumMeters, 2, 100), 100)) { s.WanderMaximumMeters = distance; changed = true; }
        var pause = s.BreakPauseMinimumSeconds; if (ResponsiveInputInt(this.FarmingLabel("Minimum idle seconds between walks"), ref pause)) { s.BreakPauseMinimumSeconds = Math.Clamp(pause, 1, 120); changed = true; }
        pause = s.BreakPauseMaximumSeconds; if (ResponsiveInputInt(this.FarmingLabel("Maximum idle seconds between walks"), ref pause)) { s.BreakPauseMaximumSeconds = Math.Clamp(pause, s.BreakPauseMinimumSeconds, 120); changed = true; }
        if (ImGui.Button(this.FarmingLabel("Save my position for breaks")) && this.objectTable.LocalPlayer is { } player)
        { s.IdleSpots.Add(new() { Name = $"Spot {s.IdleSpots.Count + 1}", Zone = this.clientState.TerritoryType, X = player.Position.X, Y = player.Position.Y, Z = player.Position.Z }); changed = true; }
        foreach (var spot in s.IdleSpots.ToArray()) if (ImGui.SmallButton($"Remove {spot.Name} ({spot.Zone})")) { s.IdleSpots.Remove(spot); changed = true; }
        foreach (var zone in new uint[] { 129, 130, 132, 418, 628, 819, 820, 962, 963, 1185, 1186 })
        {
            if (!this.EnumerateAetheryteHints(zone).Any()) continue;
            var selected = s.BreakCities.Contains(zone);
            var name = this.dataManager.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>().GetRowOrDefault(zone)?.PlaceName.Value.Name.ToString() ?? zone.ToString();
            if (ResponsiveCheckbox($"Break in {name}", ref selected)) { if (selected) s.BreakCities.Add(zone); else s.BreakCities.Remove(zone); changed = true; }
        }
        if (changed) this.configuration.Save();
    }

    private void DrawFarmingBreakQuickControls()
    {
        var s = this.configuration.FarmingRun;
        var activity = FarmingIdlePolicy.Activity(s) switch { FarmingBreakActivity.SavedSpot => "idle at a saved spot", FarmingBreakActivity.WanderInCity => "wander in a selected city", _ => "idle in a selected city" };
        ImGui.TextWrapped(s.ScheduledBreaks ? $"Breaks: every {s.FatesBeforeBreak} FATEs, {s.BreakMinimumMinutes}-{s.BreakMaximumMinutes} minutes; {activity}."
            : "Scheduled breaks are off. Configure breaks in Run plan or request a single break below.");
        ImGui.BeginDisabled(this.farmingRun is not { IsPaused: false });
        try
        {
            if (this.farmingBreak.Active)
            {
                if (DashboardWrappedButton("endBreak", "Finish break and return to FATEs", 30))
                { this.farmingBreak.EndEarly(DateTime.UtcNow); this.farmingBreakMoveAfter = default; }
            }
            else if (DashboardWrappedButton("requestBreak", this.farmingBreakRequested ? "Cancel pending break" : "Take a break after the current FATE", 30))
                this.farmingBreakRequested = !this.farmingBreakRequested;
        }
        finally { ImGui.EndDisabled(); }
    }
}
