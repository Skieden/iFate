using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Numerics;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using Dalamud.Bindings.ImGui;
using Dalamud.Data;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.Command;
using Dalamud.Game.Gui.NamePlate;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using iFate;
using iFate.Content;
using iFate.Services;
using iFate.Services.Combat;
using iFate.Services.Combat.Backends;
using iFate.Services.Persistence;
using Lumina.Excel.Sheets;
using static iFate.Windows.FateDisplayHelpers;
using Telepo = FFXIVClientStructs.FFXIV.Client.Game.UI.Telepo;

namespace iFate.Windows;

public sealed partial class MainWindow : Window, IDisposable
{
    private void DrawZoneStatsBoard()
    {
        var height = this.configuration.CompactWindow ? 210f : 250f;
        if (!this.BeginCollapsiblePanel("iFateZoneBoard", "Zone stats", new Vector2(0f, height)))
        {
            return;
        }

        if (!this.configuration.ShowZoneStats)
        {
            ImGui.TextWrapped("Zone statistics are hidden in tracker controls.");
            EndCollapsiblePanel();
            return;
        }

        var territory = this.clientState.TerritoryType;
        var zoneSnapshot = this.configuration.ZoneSnapshots.FirstOrDefault(snapshot => snapshot.TerritoryTypeRowId == territory);
        if (zoneSnapshot is null)
        {
            ImGui.TextWrapped("No zone history collected yet for this territory.");
            EndCollapsiblePanel();
            return;
        }

        ImGui.TextUnformatted(zoneSnapshot.ZoneName);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Observed {zoneSnapshot.ObservationCount} ticks  |  Avg live {ComputeAverage(zoneSnapshot.TotalLiveFatesObserved, zoneSnapshot.ObservationCount):0.0}");
        ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), BuildZoneTrendLabel(zoneSnapshot));
        ImGui.TextWrapped($"Bonus sightings {zoneSnapshot.BonusObservations}  |  Boss-style windows {zoneSnapshot.BossObservations}  |  Farm-ready windows {zoneSnapshot.FarmPriorityObservations}");
        ImGui.TextWrapped($"High urgency share {ComputePercent(zoneSnapshot.HighUrgencyObservations, zoneSnapshot.ObservationCount)}  |  Last update {FormatSeenAgo(zoneSnapshot.LastUpdateUtc)}");

        EndCollapsiblePanel();
    }
    private void DrawRecentSightingsBoard()
    {
        var height = this.configuration.CompactWindow ? 210f : 250f;
        if (!this.BeginCollapsiblePanel("iFateRecentBoard", "Recent inbox activity", new Vector2(0f, height)))
        {
            return;
        }

        if (!this.configuration.EnableSightingsInbox)
        {
            ImGui.TextWrapped("Sightings inbox capture is turned off in tracker controls.");
            EndCollapsiblePanel();
            return;
        }

        var recentRecords = this.configuration.SightingsInbox
            .OrderByDescending(record => record.LastSeenUtc)
            .Take(6)
            .ToList();
        if (recentRecords.Count == 0)
        {
            ImGui.TextWrapped("No recent sightings saved yet.");
            EndCollapsiblePanel();
            return;
        }

        foreach (var record in recentRecords)
        {
            var liveMatch = this.Sightings.FindVisibleSightingMatch(record);
            ImGui.TextUnformatted(record.Name);
            ImGui.TextColored(
                new Vector4(0.68f, 0.68f, 0.74f, 1f),
                $"{record.ZoneName}  |  {(liveMatch is null ? FormatSeenAgo(record.LastSeenUtc) : "live now")}  |  {(liveMatch is null ? record.Source : "Verified live")}");
            var tagLine = this.Sightings.BuildSightingTagLine(record);
            if (!string.IsNullOrEmpty(tagLine))
            {
                ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), tagLine);
            }
            else if (!string.IsNullOrWhiteSpace(record.DetailLabel))
            {
                ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), record.DetailLabel);
            }
        }

        EndCollapsiblePanel();
    }

    private void DrawFateTable()
    {
        var compactTable = this.UseCompactLayout(980f);
        var columnCount = compactTable ? 5 : 8;
        if (!ImGui.BeginTable("iFateTable", columnCount, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.ScrollY))
        {
            return;
        }

        ImGui.TableSetupColumn("Track", ImGuiTableColumnFlags.WidthFixed, 58f);
        ImGui.TableSetupColumn("FATE");
        if (!compactTable)
        {
            ImGui.TableSetupColumn("Signal", ImGuiTableColumnFlags.WidthFixed, 84f);
            ImGui.TableSetupColumn("Lvl", ImGuiTableColumnFlags.WidthFixed, 52f);
        }
        ImGui.TableSetupColumn("Progress", ImGuiTableColumnFlags.WidthFixed, 96f);
        ImGui.TableSetupColumn("Time", ImGuiTableColumnFlags.WidthFixed, 78f);
        ImGui.TableSetupColumn("Distance", ImGuiTableColumnFlags.WidthFixed, 82f);
        if (!compactTable)
        {
            ImGui.TableSetupColumn("State", ImGuiTableColumnFlags.WidthFixed, 88f);
        }

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableHeadersRow();

        foreach (var fate in this.visibleFates)
        {
            ImGui.TableNextRow();

            ImGui.TableSetColumnIndex(0);
            var trackLabel = fate.Key == this.selectedFateKey ? "Live" : "Track";
            if (ImGui.SmallButton($"{trackLabel}##{fate.Key}"))
            {
                this.SelectTrackedFate(fate, ActivityJournalOrigin.Manual, "Tracking", fate.Key == this.selectedFateKey ? "Refocused tracked live FATE" : "Tracked live FATE from table");
            }

            ImGui.TableSetColumnIndex(1);
            var nameColor = fate.IsNearest
                ? new Vector4(0.92f, 0.88f, 0.64f, 1f)
                : fate.UrgencyColor;
            ImGui.TextColored(nameColor, fate.Name);
            ImGui.SameLine(0f, 8f);
            ImGui.TextColored(GetFateTypeColor(fate.Behavior), $"[{fate.FateTypeLabel}]");
            if (compactTable)
            {
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"{fate.ZoneName}  |  {fate.UrgencyLabel}  |  {fate.LevelText}  |  {fate.StateLabel}");
            }
            else
            {
                if (!string.IsNullOrEmpty(fate.ZoneName))
                {
                    ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), fate.ZoneName);
                }

                ImGui.TableSetColumnIndex(2);
                ImGui.TextColored(fate.UrgencyColor, fate.UrgencyLabel);

                ImGui.TableSetColumnIndex(3);
                ImGui.TextUnformatted(fate.LevelText);
            }

            ImGui.TableSetColumnIndex(compactTable ? 2 : 4);
            ImGui.ProgressBar(fate.ProgressRatio, new Vector2(-1f, 0f), fate.ProgressLabel);

            ImGui.TableSetColumnIndex(compactTable ? 3 : 5);
            ImGui.TextUnformatted(fate.TimeRemainingLabel);

            ImGui.TableSetColumnIndex(compactTable ? 4 : 6);
            ImGui.TextUnformatted(fate.DistanceLabel);

            if (!compactTable)
            {
                ImGui.TableSetColumnIndex(7);
                ImGui.TextUnformatted(fate.StateLabel);
            }
        }

        ImGui.EndTable();
    }

    private FateViewModel? GetSelectedFate()
    {
        if (this.visibleFates.Count == 0)
        {
            return null;
        }

        foreach (var fate in this.visibleFates)
        {
            if (fate.Key == this.selectedFateKey)
            {
                return fate;
            }
        }

        return this.visibleFates[0];
    }

    internal IFate? GetLiveFateByKey(string fateKey)
    {
        foreach (var fate in this.fateTable)
        {
            if (fate is null || !this.fateTable.IsValid(fate))
            {
                continue;
            }

            if (fate.TerritoryType.RowId != this.clientState.TerritoryType)
            {
                continue;
            }

            if (BuildFateKey(fate) == fateKey)
            {
                return fate;
            }
        }

        return null;
    }

    // Normalize strings for fuzzy comparisons: remove punctuation, collapse whitespace, lower-case
    private static string NormalizeForMatching(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var s = input.Trim().ToLowerInvariant();
        s = Regex.Replace(s, "[^a-z0-9\\s]", " ");
        s = Regex.Replace(s, "\\s+", " ");
        return s.Trim();
    }

    private static int LevenshteinDistance(string s, string t)
    {
        if (s is null) s = string.Empty;
        if (t is null) t = string.Empty;
        var n = s.Length;
        var m = t.Length;
        if (n == 0) return m;
        if (m == 0) return n;

        var d = new int[n + 1, m + 1];
        for (int i = 0; i <= n; i++) d[i, 0] = i;
        for (int j = 0; j <= m; j++) d[0, j] = j;
        for (int i = 1; i <= n; i++)
        {
            for (int j = 1; j <= m; j++)
            {
                var cost = s[i - 1] == t[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
            }
        }
        return d[n, m];
    }

    private static double NormalizedSimilarity(string a, string b)
    {
        var na = NormalizeForMatching(a);
        var nb = NormalizeForMatching(b);
        if (string.IsNullOrEmpty(na) && string.IsNullOrEmpty(nb)) return 1.0;
        if (string.IsNullOrEmpty(na) || string.IsNullOrEmpty(nb)) return 0.0;
        var dist = LevenshteinDistance(na, nb);
        var max = Math.Max(na.Length, nb.Length);
        if (max == 0) return 0.0;
        return 1.0 - (double)dist / (double)max;
    }
}
