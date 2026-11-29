using System.Numerics;
using Dalamud.Bindings.ImGui;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private FarmingRun? displayLegacySession;
    private FarmingRun? displayLastManagedRun;
    private FarmingRun? DisplaySession => this.farmingRun ?? (this.displayLastManagedRun is { } managed && (this.displayLegacySession is null || managed.StartedUtc >= this.displayLegacySession.StartedUtc) ? managed : this.displayLegacySession);
    private FarmingWalletMeter? displayWalletMeter;
    private FarmingRun? displayObservedRun;
    private PlayerResourceSnapshot displaySessionResources;
    private DateTime displaySessionResourceAfter;
    private ulong displaySessionResourceCharacter;
    private uint displaySessionResourceJob;

    private void UpdateSessionDisplay(DateTime now)
    {
        var character = this.playerState.ContentId;
        var job = this.objectTable.LocalPlayer?.ClassJob.RowId ?? 0;
        if (now >= this.displaySessionResourceAfter || character != this.displaySessionResourceCharacter || job != this.displaySessionResourceJob)
        {
            this.displaySessionResourceAfter = now.AddSeconds(1);
            this.displaySessionResources = this.GetPlayerResourceSnapshot();
            this.displaySessionResourceCharacter = character; this.displaySessionResourceJob = job;
        }
        if (this.farmingRun is null && this.configuration.EnableContinuousFateAutomation)
        {
            if (this.displayLegacySession is null || this.displayLegacySession.IsPaused || this.displayLegacySession.CharacterId != this.playerState.ContentId)
                this.displayLegacySession = new FarmingRun(now, this.playerState.ContentId, this.GetCurrentPlayerLevel());
        }
        else if (this.displayLegacySession is { IsPaused: false }) this.displayLegacySession.SetPaused(true, now);
        var run = this.DisplaySession;
        if (!ReferenceEquals(run, this.displayObservedRun))
        { this.displayObservedRun = run; this.displayWalletMeter = run is null ? null : new FarmingWalletMeter(this.displaySessionResources.BicolorGemstones); }
        this.displayWalletMeter?.Observe(this.displaySessionResources.BicolorGemstones, run?.IsPaused != false || this.farmingBreak.Active);
    }

    private void DrawSessionDisplay()
    {
        var run = this.DisplaySession;
        var settings = this.configuration.FarmingRun;
        var legacyActive = this.farmingRun is null && this.configuration.EnableContinuousFateAutomation;
        var now = this.farmingBreak.StartedUtc ?? DateTime.UtcNow;
        var elapsed = run?.Elapsed(now) ?? TimeSpan.Zero;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        var count = run?.CompletedFates ?? 0;
        var rate = elapsed.TotalMinutes >= 1 ? count / elapsed.TotalHours : 0;
        var gains = this.displayWalletMeter?.Gained ?? 0;
        string Clock(TimeSpan value) => $"{(int)Math.Max(0, value.TotalHours):00}:{value.Minutes:00}:{value.Seconds:00}";
        var remaining = !legacyActive && settings.MinuteLimit > 0 ? Clock(TimeSpan.FromSeconds(Math.Max(0, settings.MinuteLimit * 60d - elapsed.TotalSeconds))) : "No time limit";
        var remainingLabel = !legacyActive && settings.MinuteLimit > 0 ? "Until time limit" : "Endless run";
        if (!legacyActive && settings.MinuteLimit == 0 && settings.FateLimit > count && count >= 2 && rate > 0)
        { remaining = Clock(TimeSpan.FromHours(Math.Min(TimeSpan.MaxValue.TotalHours - 1, (settings.FateLimit - count) / rate))); remainingLabel = "Estimated to FATE goal"; }
        if (run is { IsPaused: true } && this.farmingRun is null) { remaining = "Finished"; remainingLabel = "Session ended"; }
        else if (!legacyActive && settings.FateLimit > 0 && count >= settings.FateLimit) { remaining = "Goal reached"; remainingLabel = "Finishing safely"; }
        var tiles = new (string Title, string Value, string Detail)[]
        {
            ("ELAPSED", Clock(elapsed), run is null ? "Start a run to begin" : run.IsPaused ? this.farmingRun is null ? "Finished" : "Paused" : this.farmingBreak.Active ? "On break" : "Active time"),
            ("FATES", !legacyActive && settings.FateLimit > 0 ? $"{count} / {settings.FateLimit}" : count.ToString(), run is null ? "No session" : elapsed.TotalMinutes >= 1 ? $"{rate:0.0} per hour" : "Calculating..."),
            ("GEMSTONES", $"+{gains:N0}", settings.GemstoneBalanceTarget > 0 ? $"Wallet {this.displaySessionResources.BicolorGemstones:N0} / {settings.GemstoneBalanceTarget:N0}" : $"Wallet {this.displaySessionResources.BicolorGemstones:N0} / 1,500"),
            ("REMAINING", remaining, remainingLabel),
        };
        ImGui.TextColored(this.DashboardAccent, "SESSION");
        var columns = ResponsiveColumns(165, 4);
        if (ImGui.BeginTable("sessionStats", columns, ImGuiTableFlags.SizingStretchSame))
        {
            for (var i = 0; i < tiles.Length; i++)
            {
                if (i % columns == 0) ImGui.TableNextRow(); ImGui.TableSetColumnIndex(i % columns); ImGui.PushID(i);
                ImGui.PushStyleColor(ImGuiCol.ChildBg, this.DashboardSurface);
                ImGui.BeginChild("sessionTile", new Vector2(0, DashboardCardHeight(ImGui.GetContentRegionAvail().X, tiles[i].Title, tiles[i].Value, tiles[i].Detail)), false, ImGuiWindowFlags.AlwaysUseWindowPadding);
                DashboardWrappedText(this.DashboardMuted, tiles[i].Title); ImGui.TextWrapped(tiles[i].Value);
                DashboardWrappedText(this.DashboardMuted, tiles[i].Detail);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(tiles[i].Detail);
                this.RecordDashboardCardFit("session " + tiles[i].Title);
                ImGui.EndChild(); ImGui.PopStyleColor(); ImGui.PopID();
            }
            ImGui.EndTable();
        }
        this.DrawCurrentZoneRank();
        ImGui.TextWrapped(this.chocoboCompanion.Summary);
        if (this.displaySessionResources.NeededExp > 0)
        {
            var ratio = Math.Clamp((float)this.displaySessionResources.CurrentExp / this.displaySessionResources.NeededExp, 0, 1);
            ImGui.TextColored(this.DashboardMuted, $"Level {this.displaySessionResources.Level}  /  {this.displaySessionResources.CurrentExp:N0} of {this.displaySessionResources.NeededExp:N0} XP");
            ImGui.ProgressBar(ratio, new Vector2(-1, 7), "");
        }
        if (settings.FateLimit > 0) ImGui.ProgressBar(Math.Clamp((float)count / settings.FateLimit, 0, 1), new Vector2(-1, 7), "");
        if (ImGui.CollapsingHeader("Up next"))
        {
            var next = this.automationFates.Where(f => f.Key != this.activeFateInteraction?.FateKey && this.ManagedRunAccepts(f)
                && (!this.configuration.EnforcePlayerLevelRequirementForFates || this.IsFateEligibleForPlayerLevel(f, this.GetCurrentPlayerLevel()))
                && (f.TimeRemainingSeconds > 0 || f.IsWaitingForStart) && f.ProgressPercent < 100).Take(5).ToArray();
            foreach (var fate in next) ImGui.TextWrapped($"{fate.Name}  /  {fate.TimeRemainingLabel}  /  {fate.ProgressPercent:0}%");
            if (next.Length == 0) ImGui.TextColored(this.DashboardMuted, "Waiting for another eligible FATE.");
        }
        ImGui.Spacing();
    }
}
