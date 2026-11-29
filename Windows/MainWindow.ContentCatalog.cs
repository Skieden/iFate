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
    private void DrawContentCatalogSummary()
    {
        ImGui.TextWrapped("Permanent FATE progression currently tracked by iFate. Time-limited crossover events are intentionally left out so the planner stays reliable.");
        ImGui.Spacing();

        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputTextWithHint("##FateContentSearch", "Search rewards, campaigns, or zones...", ref this.contentSearchQuery, 128))
        {
            // Search query updated
        }
        ImGui.Spacing();

        var campaigns = FateContentCatalog.CampaignSummaries();

        if (!ImGui.BeginTabBar("iFateContentCatalogTabs"))
        {
            return;
        }

        this.DrawCampaignTab(
            "Shared FATEs",
            campaigns.Where(campaign => string.Equals(campaign.Category, "Shared FATE", StringComparison.Ordinal)));
        this.DrawCampaignTab(
            "ARR Zodiac",
            campaigns.Where(campaign => string.Equals(campaign.CampaignKey, "arr_atma", StringComparison.Ordinal)));
        this.DrawCampaignTab(
            "Resistance",
            campaigns.Where(campaign => campaign.CampaignKey.StartsWith("resistance_", StringComparison.Ordinal)));
        this.DrawCampaignTab(
            "Phantom Weapons",
            campaigns.Where(campaign => campaign.CampaignKey.StartsWith("phantom_", StringComparison.Ordinal)));

        ImGui.EndTabBar();
    }

    private void DrawCampaignTab(string label, IEnumerable<FateCampaignSummary> campaigns)
    {
        if (!ImGui.BeginTabItem(label))
        {
            return;
        }

        var availableCampaigns = campaigns.ToList();
        var query = this.contentSearchQuery.Trim();
        var visibleCampaigns = string.IsNullOrEmpty(query)
            ? availableCampaigns
            : availableCampaigns.Where(campaign => CampaignMatchesSearch(campaign, query)).ToList();

        ImGui.Spacing();
        if (visibleCampaigns.Count == 0)
        {
            ImGui.TextColored(
                new Vector4(0.98f, 0.45f, 0.38f, 1f),
                string.IsNullOrEmpty(query)
                    ? "No campaigns are available in this section."
                    : "No campaigns in this tab match your search.");
        }
        else
        {
            foreach (var campaign in visibleCampaigns)
            {
                this.DrawCampaignItem(campaign);
            }
        }

        ImGui.EndTabItem();
    }

    private static bool CampaignMatchesSearch(FateCampaignSummary campaign, string query)
        => campaign.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
            || campaign.Category.Contains(query, StringComparison.OrdinalIgnoreCase)
            || campaign.Detail.Contains(query, StringComparison.OrdinalIgnoreCase)
            || campaign.Goal.Contains(query, StringComparison.OrdinalIgnoreCase);

    private void DrawCampaignItem(FateCampaignSummary campaign)
    {
        var progress = this.GetCampaignProgress(campaign);
        ImGui.PushID(campaign.CampaignKey);
        ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), $"{campaign.Category}: {campaign.Title}");
        ImGui.TextWrapped(campaign.Detail);
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), campaign.Goal);
        ImGui.ProgressBar(progress.Ratio, new Vector2(-1f, 0f), $"{progress.Current}/{progress.Target}");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), progress.ProgressLabel);
        if (ImGui.SmallButton("Reset campaign"))
        {
            this.ResetCampaignProgress(campaign.CampaignKey);
        }
        ImGui.Spacing();
        ImGui.PopID();
    }

    private IReadOnlyList<FateZoneContentEntry> GetZoneContentEntries(FateViewModel? selectedFate)
    {
        var zoneName = selectedFate?.ZoneName;
        if (string.IsNullOrWhiteSpace(zoneName))
        {
            zoneName = this.visibleFates.FirstOrDefault()?.ZoneName;
        }

        return FateContentCatalog.ForZone(zoneName ?? string.Empty);
    }

    private IReadOnlyList<FateZoneContentEntry> GetZoneContentEntries(uint territoryTypeRowId)
    {
        var zoneName = this.GetZoneName(territoryTypeRowId);
        return string.IsNullOrWhiteSpace(zoneName)
            ? []
            : FateContentCatalog.ForZone(zoneName);
    }

    internal string? GetZoneName(uint territoryTypeRowId)
    {
        if (territoryTypeRowId == 0)
        {
            return null;
        }

        var territorySheet = this.dataManager.GetExcelSheet<TerritoryType>();
        if (territorySheet is null)
        {
            return null;
        }

        var territory = territorySheet.GetRow(territoryTypeRowId);
        if (territory.RowId != territoryTypeRowId)
        {
            return null;
        }

        var zoneName = territory.PlaceName.ValueNullable?.Name.ToString();
        return string.IsNullOrWhiteSpace(zoneName) ? null : zoneName;
    }

    private uint ResolveTerritoryTypeRowId(string zoneName)
    {
        var normalizedZoneName = FateContentCatalog.Normalize(zoneName);
        if (string.IsNullOrEmpty(normalizedZoneName))
        {
            return 0;
        }

        var territorySheet = this.dataManager.GetExcelSheet<TerritoryType>();
        if (territorySheet is null)
        {
            return 0;
        }

        var fallbackTerritoryTypeRowId = 0u;
        foreach (var territory in territorySheet)
        {
            if (territory.RowId == 0 || territory.PlaceName.RowId == 0)
            {
                continue;
            }

            var territoryZoneName = territory.PlaceName.ValueNullable?.Name.ToString();
            if (FateContentCatalog.Normalize(territoryZoneName) != normalizedZoneName)
            {
                continue;
            }

            fallbackTerritoryTypeRowId = fallbackTerritoryTypeRowId == 0 ? territory.RowId : fallbackTerritoryTypeRowId;
            if (this.aetheryteList.Any(entry => entry.TerritoryId == territory.RowId
                && entry.AetheryteData.RowId != 0
                && !entry.IsApartment
                && !entry.IsSharedHouse
                && entry.SubIndex == 0))
            {
                return territory.RowId;
            }
        }

        return fallbackTerritoryTypeRowId;
    }

    private static bool IsPlausibleFateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var trimmed = name.Trim();
        if (trimmed.Length < 3)
        {
            return false;
        }

        if (trimmed.IndexOfAny(['[', ']', '{', '}', ';', '`']) >= 0)
        {
            return false;
        }

        if (trimmed.Contains("=>", StringComparison.Ordinal)
            || trimmed.Contains("::", StringComparison.Ordinal)
            || SuspiciousScriptStyleFateName.IsMatch(trimmed))
        {
            return false;
        }

        return true;
    }
}
