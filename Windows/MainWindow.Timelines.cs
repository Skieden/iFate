using System.Diagnostics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using iFate.Services;
using Lumina.Excel.Sheets;

namespace iFate.Windows;
public sealed partial class MainWindow
{
    private bool timelineSuspendedByStop;
    private TimelineLogFeed? timelineFeed;
    private CombatTimelineClock? timelineClock;
    private CombatTimeline? timelineDocument;
    private string timelineActiveId = "";
    private string timelineSourceLoaded = "";
    private int timelineImportRequest;
    private bool timelineImportPending;
    private readonly Dictionary<string, (string Source, CombatTimeline Document)> timelineParsedCache = [];
    private string timelineLoadPendingId = "";
    private string timelineImportPath = "";
    private string timelineImportText = "";
    private string timelineImportName = "Imported timeline";
    private string timelineImportStatus = "Import a cactbot .txt timeline, then bind its mechanics to alerts or RSR requests.";
    private string timelineImportTerritory = "";
    private readonly HashSet<string> timelineTriggered = [];
    private int timelineGeneration;
    private uint timelineTerritory;
    private DateTime timelineTickAfter;
    private static double TimelineWall => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    private void ResetCombatTimeline()
    {
        this.timelineClock?.Reset(); this.timelineTriggered.Clear();
        this.timelineFeed?.Disconnect(); this.timelineActiveId = "";
    }
    private CombatTimelineProfile? ActiveTimelineProfile()
    {
        var settings = this.configuration.FarmingRun;
        return settings.Timelines.FirstOrDefault(p => p.Id == settings.SelectedTimelineId && p.Territory == this.clientState.TerritoryType);
    }
    private void TickCombatTimeline()
    {
        var now = DateTime.UtcNow;
        if (now < this.timelineTickAfter) return;
        this.timelineTickAfter = now.AddMilliseconds(50);
        var settings = this.configuration.FarmingRun;
        if (!settings.TimelinesEnabled || this.timelineSuspendedByStop || !this.clientState.IsLoggedIn || this.objectTable.LocalPlayer is not { IsDead: false }
            || this.condition[ConditionFlag.BetweenAreas] || this.condition[ConditionFlag.BetweenAreas51]
            || this.IsAutomationSafetyLockoutActive())
        { if (this.timelineActiveId.Length != 0) this.ResetCombatTimeline(); return; }
        var profile = this.ActiveTimelineProfile();
        if (profile is null) { if (this.timelineActiveId.Length != 0) this.ResetCombatTimeline(); return; }
        if (this.timelineActiveId != profile.Id || this.timelineSourceLoaded != profile.Source || this.timelineTerritory != this.clientState.TerritoryType)
        {
            this.ResetCombatTimeline();
            if (!this.timelineParsedCache.TryGetValue(profile.Id, out var parsed) || parsed.Source != profile.Source)
            {
                if (this.timelineLoadPendingId != profile.Id)
                {
                    this.timelineLoadPendingId = profile.Id;
                    _ = this.ParseTimelineInBackground(profile.Id, profile.Source);
                }
                return;
            }
            this.timelineDocument = parsed.Document; this.timelineClock = new(parsed.Document);
            this.timelineActiveId = profile.Id; this.timelineSourceLoaded = profile.Source;
            this.timelineTerritory = this.clientState.TerritoryType;
        }
        this.timelineFeed ??= new(this.pluginInterface); this.timelineFeed.Connect();
        var wall = TimelineWall;
        var budget = Stopwatch.StartNew();
        for (var i = 0; i < 100 && budget.ElapsedMilliseconds < 4 && this.timelineFeed.TryRead(out var log); i++)
        {
            // Discard buffered events from before a reset/load; never replay stale mechanics.
            if (now - log.ReceivedUtc > TimeSpan.FromSeconds(2)) continue;
            var eventWall = wall;
            if (log.Fields.Length > 1 && DateTimeOffset.TryParse(log.Fields[1], System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var eventTime))
            {
                var delay = (now - eventTime.UtcDateTime).TotalSeconds;
                if (delay is >= 0 and <= 2) eventWall -= delay;
            }
            this.timelineClock!.Feed(log.Fields, log.Raw, log.Legacy, eventWall);
        }
        this.timelineClock!.Advance(wall);
        if (this.timelineGeneration != this.timelineClock.Generation)
        { this.timelineGeneration = this.timelineClock.Generation; this.timelineTriggered.Clear(); }
        if (!this.timelineClock.Running || !this.condition[ConditionFlag.InCombat]) return;
        var time = this.timelineClock.Time(wall);
        foreach (var entry in this.timelineDocument!.Entries.Where(e => !e.Hidden && e.Time >= time - 1 && e.Time <= time + 30))
        {
            foreach (var binding in profile.Reactions.Where(r => r.Enabled && r.Name == entry.Name
                && (r.JobId == 0 || r.JobId == this.objectTable.LocalPlayer.ClassJob.RowId)))
            {
                var key = $"{entry.Line}:{profile.Reactions.IndexOf(binding)}";
                if (time < entry.Time - Math.Clamp(binding.LeadSeconds, 0, 30) || this.timelineTriggered.Contains(key)) continue;
                var accepted = false;
                if (binding.Action == FarmingReactionAction.Alert) { this.ShowToast($"{entry.Name} in {Math.Max(0, entry.Time - time):0.0}s", 4000); accepted = true; }
                else if (this.activeFateInteraction is { RotationSolverCombatActive: true } encounter)
                {
                    var intent = new JobCombatIntent(JobCombatPattern.SingleTarget, entry.Name, binding.Special, 60, Math.Clamp(binding.DurationSeconds, 1, 10), 5);
                    if (encounter.JobCombatRequests.CanRequest(intent, now) && this.rotationSolverIpc.GetSupportedSpecialCommands().Contains(binding.Special))
                        accepted = this.rotationSolverIpc.TryRequestSpecial(binding.Special, intent.Duration);
                    if (accepted) { encounter.JobCombatRequests.Accepted(intent, now); this.farmingReactionHoldUntil = now.AddSeconds(intent.Duration); }
                }
                if (accepted) this.timelineTriggered.Add(key);
            }
        }
    }
    private async Task ParseTimelineInBackground(string id, string source)
    {
        try
        {
            var result = await Task.Run(() => CombatTimelineParser.Parse(source), this.backgroundLifetime.Token);
            await this.framework.RunOnFrameworkThread(() =>
            {
                if (this.backgroundLifetime.IsCancellationRequested) return;
                if (result.Timeline is not null) this.timelineParsedCache[id] = (source, result.Timeline);
                else this.timelineImportStatus = string.Join("\n", result.Errors);
                // A bad saved profile stays disabled rather than being reparsed every frame.
                if (result.Timeline is null) this.configuration.FarmingRun.TimelinesEnabled = false;
                this.timelineLoadPendingId = "";
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!this.backgroundLifetime.IsCancellationRequested) await this.framework.RunOnFrameworkThread(() =>
            { if (!this.backgroundLifetime.IsCancellationRequested) { this.timelineLoadPendingId = ""; this.timelineSuspendedByStop = true; this.timelineImportStatus = "Timeline load failed: " + ex.Message; } });
        }
    }
    private void QueueTimelineImport(bool fromFile)
    {
        if (this.timelineImportPending) return;
        if (!uint.TryParse(this.timelineImportTerritory, out var territory) || territory == 0)
        { this.timelineImportStatus = "Set a valid territory ID or use Current zone before importing."; return; }
        var request = ++this.timelineImportRequest; this.timelineImportPending = true;
        this.timelineImportStatus = "Reading and validating timeline...";
        _ = this.ImportTimelineInBackground(fromFile ? this.timelineImportPath.Trim().Trim('"') : null,
            this.timelineImportText, this.timelineImportName, territory, request);
    }
    private async Task ImportTimelineInBackground(string? path, string pasted, string name, uint territory, int request)
    {
        try
        {
            var result = await Task.Run(() =>
            {
                var source = pasted;
                if (path is not null)
                {
                    var file = new System.IO.FileInfo(path);
                    if (!file.Exists || file.Length > 2_000_000) throw new System.IO.IOException("File missing or larger than 2 MB.");
                    source = System.IO.File.ReadAllText(file.FullName);
                }
                return (Source: source, Parsed: CombatTimelineParser.Parse(source));
            }, this.backgroundLifetime.Token);
            await this.framework.RunOnFrameworkThread(() =>
            {
                if (this.backgroundLifetime.IsCancellationRequested || request != this.timelineImportRequest) return;
                this.timelineImportPending = false;
                if (result.Parsed.Timeline is null) { this.timelineImportStatus = string.Join("\n", result.Parsed.Errors); return; }
                var settings = this.configuration.FarmingRun;
                if (settings.Timelines.Count >= 32) { this.timelineImportStatus = "Remove a profile before importing another (32 maximum)."; return; }
                var profile = new CombatTimelineProfile { Name = name, Territory = territory, Source = result.Source };
                foreach (var mechanic in result.Parsed.Timeline.Entries.Where(e => !e.Hidden).Select(e => e.Name).Distinct())
                    profile.Reactions.Add(new() { Name = mechanic, Enabled = false });
                settings.Timelines.Add(profile); settings.SelectedTimelineId = profile.Id; this.configuration.Save();
                this.timelineParsedCache[profile.Id] = (result.Source, result.Parsed.Timeline);
                this.timelineImportStatus = $"Imported {result.Parsed.Timeline.Entries.Count} entries. Enable the mechanics you want alerts/reactions for.";
                this.ResetCombatTimeline();
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!this.backgroundLifetime.IsCancellationRequested) await this.framework.RunOnFrameworkThread(() =>
            { if (!this.backgroundLifetime.IsCancellationRequested) { this.timelineImportPending = false; this.timelineImportStatus = "Import failed: " + ex.Message; } });
        }
    }
    private void DrawCombatTimelines()
    {
        var settings = this.configuration.FarmingRun; var changed = false;
        var enabled = settings.TimelinesEnabled;
        if (ImGui.Checkbox("Enable timeline playback and configured reactions", ref enabled)) { settings.TimelinesEnabled = enabled; changed = true; this.timelineSuspendedByStop = false; if (!enabled) this.ResetCombatTimeline(); }
        ImGui.TextWrapped(this.timelineFeed?.Status ?? "IINACT connects when an enabled profile matches the current zone.");
        ImGui.TextWrapped(this.timelineClock?.LastSync ?? "Waiting for a matching timeline.");
        if (this.timelineClock is { } clock) ImGui.TextUnformatted($"Timeline: {clock.Time(TimelineWall):0.0}s | {(clock.Running ? "Running" : "Awaiting sync")}");
        if (ImGui.Button(this.timelineSuspendedByStop ? "Re-arm timeline after stop" : "Reset timeline"))
        { this.timelineSuspendedByStop = false; this.ResetCombatTimeline(); }
        ImGui.TextWrapped(this.timelineImportStatus);
        if (ImGui.CollapsingHeader("Import cactbot timeline"))
        {
            ImGui.InputText("Profile name", ref this.timelineImportName, 160);
            ImGui.InputText("Territory ID", ref this.timelineImportTerritory, 12); ImGui.SameLine();
            if (ImGui.SmallButton("Current zone")) this.timelineImportTerritory = this.clientState.TerritoryType.ToString();
            ImGui.InputText("Timeline .txt path", ref this.timelineImportPath, 1000);
            if (ImGui.Button("Import file")) this.QueueTimelineImport(true);
            ImGui.InputTextMultiline("Paste timeline text", ref this.timelineImportText, 2000000, new System.Numerics.Vector2(-1, 120));
            if (ImGui.Button("Import pasted text")) this.QueueTimelineImport(false);
            ImGui.TextWrapped("Imports plain timeline data: events, labels, hideall, duration, window, sync, jump and forcejump. JavaScript trigger/translation files are not executed. Unsupported input is rejected with its line number.");
        }
        var selected = settings.Timelines.FirstOrDefault(p => p.Id == settings.SelectedTimelineId);
        if (ImGui.BeginCombo("Timeline profile", selected?.Name ?? "Choose profile"))
        {
            foreach (var profile in settings.Timelines)
                if (ImGui.Selectable($"{profile.Name} (zone {profile.Territory})##{profile.Id}", profile == selected))
                { settings.SelectedTimelineId = profile.Id; changed = true; this.ResetCombatTimeline(); }
            ImGui.EndCombo();
        }
        if (selected is not null)
        {
            if (ImGui.Button("Delete selected profile")) { settings.Timelines.Remove(selected); settings.SelectedTimelineId = ""; changed = true; this.ResetCombatTimeline(); selected = null; }
        }
        if (selected is not null && ImGui.CollapsingHeader("Mechanic reactions"))
        {
            var specials = this.rotationSolverIpc.GetSupportedSpecialCommands();
            for (var i = 0; i < selected.Reactions.Count; i++)
            {
                var reaction = selected.Reactions[i]; ImGui.PushID(i);
                var on = reaction.Enabled; if (ImGui.Checkbox(reaction.Name, ref on)) { reaction.Enabled = on; changed = true; }
                if (on)
                {
                    var lead = reaction.LeadSeconds; if (ImGui.SliderInt("Seconds before mechanic", ref lead, 0, 30)) { reaction.LeadSeconds = lead; changed = true; }
                    var action = (int)reaction.Action; if (ImGui.Combo("Response", ref action, "Alert\0RSR special (iFate-owned combat only)\0")) { reaction.Action = (FarmingReactionAction)action; changed = true; }
                    var selectedJob = reaction.JobId == 0 ? "Any combat job" : this.dataManager.GetExcelSheet<ClassJob>().GetRowOrDefault(reaction.JobId)?.Abbreviation.ToString() ?? "Unavailable job";
                    if (ImGui.BeginCombo("Job", selectedJob))
                    {
                        if (ImGui.Selectable("Any combat job", reaction.JobId == 0)) { reaction.JobId = 0; changed = true; }
                        foreach (var job in this.dataManager.GetExcelSheet<ClassJob>().Where(j => j.Role != 0))
                            if (ImGui.Selectable($"{job.Abbreviation}##{job.RowId}", reaction.JobId == job.RowId)) { reaction.JobId = job.RowId; changed = true; }
                        ImGui.EndCombo();
                    }
                    if (reaction.Action == FarmingReactionAction.RotationSolverSpecial)
                    {
                        if (ImGui.BeginCombo("Special", reaction.Special)) { foreach (var special in specials) if (ImGui.Selectable(special, special == reaction.Special)) { reaction.Special = special; changed = true; } ImGui.EndCombo(); }
                        var duration = reaction.DurationSeconds; if (ImGui.SliderInt("Request duration", ref duration, 1, 10)) { reaction.DurationSeconds = duration; changed = true; }
                    }
                }
                ImGui.PopID();
            }
        }
        if (this.timelineDocument is not null && this.timelineClock is { Running: true } active)
        {
            var time = active.Time(TimelineWall); ImGui.Separator(); ImGui.TextUnformatted("Coming up");
            foreach (var entry in this.timelineDocument.Entries.Where(e => !e.Hidden && e.Time + e.Duration >= time).Take(8))
                ImGui.TextUnformatted($"{Math.Max(0, entry.Time - time),5:0.0}s | {entry.Name}" + (entry.Duration > 0 ? $" ({entry.Duration:0.0}s)" : ""));
        }
        if (changed) this.configuration.Save();
    }
}
