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
    private bool HasActiveLiveFateFilters()
        => this.configuration.ShowOnlyBonusFates
            || this.configuration.ShowOnlyLikelyBossFates
            || this.configuration.ShowOnlyFarmPriority;

    private bool MatchesActiveLiveFateFilters(FateViewModel fate)
    {
        if (!this.HasActiveLiveFateFilters())
        {
            return true;
        }

        return this.configuration.ShowOnlyBonusFates && fate.HasBonus
            || this.configuration.ShowOnlyLikelyBossFates && fate.IsLikelyBoss
            || this.configuration.ShowOnlyFarmPriority && fate.IsFarmPriority;
    }

    private void ResetLiveFateFilters()
    {
        this.configuration.ShowOnlyBonusFates = false;
        this.configuration.ShowOnlyLikelyBossFates = false;
        this.configuration.ShowOnlyFarmPriority = false;
        this.configuration.Save();
        this.lastFullFateRefreshUtc = DateTime.MinValue;
        this.SetRouteActionStatus("FATE filters reset; showing all live FATEs.", new Vector4(0.44f, 0.86f, 0.58f, 1f));
    }

    private void RefreshFates()
    {
        using var scope = this.ProfileRuntimeFunction(reportWarning: false);

        this.visibleFates.Clear();
        this.automationFates.Clear();
        this.routeRecommendations.Clear();

        if (!this.clientState.IsLoggedIn)
        {
            this.cachedAllFates.Clear();
            this.selectedFateKey = null;
            this.ResetFateDetectionState();
            return;
        }

        var territory = this.clientState.TerritoryType;
        if (this.ShouldRebuildFateCache(territory))
        {
            this.RebuildFateCache(territory);
        }

        using (this.ProfileRuntimeScope("RefreshFates.ApplyFilters", 4d, reportWarning: false))
        {
            foreach (var fate in this.cachedAllFates)
            {
                this.automationFates.Add(fate);
                if (!this.MatchesActiveLiveFateFilters(fate))
                {
                    continue;
                }

                this.visibleFates.Add(fate);
            }
        }

        using (this.ProfileRuntimeScope("RefreshFates.SortAndSelect", 4d, reportWarning: false))
        {
            this.visibleFates.Sort(CompareFatePriority);
            this.automationFates.Sort(CompareFatePriority);

            foreach (var fate in this.visibleFates.Take(3))
            {
                this.routeRecommendations.Add(fate);
            }
        }

        if (this.visibleFates.Count == 0)
        {
            this.selectedFateKey = null;
            return;
        }

        var selectedStillVisible = false;
        foreach (var fate in this.visibleFates)
        {
            if (fate.Key == this.selectedFateKey)
            {
                selectedStillVisible = true;
                break;
            }
        }

        if (!selectedStillVisible)
        {
            this.selectedFateKey = this.visibleFates[0].Key;
        }
    }

    private static int CompareFatePriority(FateViewModel left, FateViewModel right)
    {
        var priorityComparison = right.PriorityScore.CompareTo(left.PriorityScore);
        return priorityComparison != 0 ? priorityComparison : left.Distance.CompareTo(right.Distance);
    }

    private void MarkNearest(List<FateViewModel> allFates)
    {
        string? nearestKey = null;
        var nearestDistance = float.MaxValue;
        foreach (var fate in allFates)
        {
            if (fate.Distance < nearestDistance)
            {
                nearestDistance = fate.Distance;
                nearestKey = fate.Key;
            }
        }

        if (nearestKey is null)
        {
            return;
        }

        for (var i = 0; i < allFates.Count; i++)
        {
            if (allFates[i].Key == nearestKey)
            {
                allFates[i] = allFates[i] with { IsNearest = true };
                break;
            }
        }
    }
}
