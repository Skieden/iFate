using System.Numerics;
using System.Reflection;
using System.Diagnostics;
using System.Threading;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.Game;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Inventory;
using Dalamud.Plugin.Services;
using iFate.Content;
using Lumina.Excel.Sheets;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private static readonly GameInventoryType[] TrackedInventoryContainers =
    [
        GameInventoryType.Inventory1,
        GameInventoryType.Inventory2,
        GameInventoryType.Inventory3,
        GameInventoryType.Inventory4,
        GameInventoryType.KeyItems,
        GameInventoryType.SaddleBag1,
        GameInventoryType.SaddleBag2,
        GameInventoryType.PremiumSaddleBag1,
        GameInventoryType.PremiumSaddleBag2,
    ];

    private static readonly IReadOnlyDictionary<string, string[]> InventoryAliasesByProgressKey = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["atma_maiden"] = ["Atma of the Maiden"],
        ["atma_archer"] = ["Atma of the Archer"],
        ["atma_goat"] = ["Atma of the Goat"],
        ["atma_ram"] = ["Atma of the Ram"],
        ["atma_lion"] = ["Atma of the Lion"],
        ["atma_fish"] = ["Atma of the Fish"],
        ["atma_water_bearer"] = ["Atma of the Water-bearer", "Atma of the Water Bearer"],
        ["atma_crab"] = ["Atma of the Crab"],
        ["atma_bull"] = ["Atma of the Bull"],
        ["atma_scales"] = ["Atma of the Scales"],
        ["atma_twins"] = ["Atma of the Twins"],
        ["atma_scorpion"] = ["Atma of the Scorpion"],
        ["phantom_azurite"] = ["Azurite Demiatma"],
        ["phantom_verdigris"] = ["Verdigris Demiatma"],
        ["phantom_malachite"] = ["Malachite Demiatma"],
        ["phantom_realgar"] = ["Realgar Demiatma"],
        ["phantom_caput_mortuum"] = ["Caput Mortuum Demiatma"],
        ["phantom_orpiment"] = ["Orpiment Demiatma"],
    };
    private readonly Dictionary<string, int> relicInventoryScanCounts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> progressSourcesByKey = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, uint>? trackedInventoryItemIds;
    private Dictionary<uint, AnimusBookDefinition>? animusBookEventItemsByRowId;
    private IReadOnlyList<FateZoneContentEntry>? inventoryBackedProgressEntries;
    private IReadOnlyList<DetectedAnimusBookInventoryState> detectedActiveAnimusBooks = [];
    private DateTime lastRelicInventorySyncUtc = DateTime.MinValue;
    private string? lastAutoDetectedAnimusBookKey;

    private readonly Dictionary<string, int> manualCompletionSelection = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> expandedManualCompletionEditors = new(StringComparer.OrdinalIgnoreCase);

    private void DrawRelicTrackerTab()
    {
        this.SyncInventoryProgress();

        ImGui.TextWrapped("iFate auto-scans carried inventory, key items, and saddlebag slots for ARR Atma and Dawntrail Demiatma. ARR Animus books now have a dedicated planner with objective tracking and G'jusana menu automation, while the remaining relic campaigns still stay in the same saved progress model.");
        ImGui.Spacing();

        if (ImGui.BeginTable("iFateRelicTrackerBoard", 2, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("ArrAtma", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("DtDemiatma", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableNextRow();

            ImGui.TableSetColumnIndex(0);
            this.DrawRelicInventoryCampaignCard("arr_atma", "ARR Zodiac Atma", "Scans your inventory for each unique Atma and marks what is already done.");

            ImGui.TableSetColumnIndex(1);
            this.DrawRelicInventoryCampaignCard("phantom_penumbrae", "Phantom Weapons Penumbrae", "Scans your inventory for DT Demiatma and shows what is still missing for the first Dawntrail relic step.");

            ImGui.EndTable();
        }

        ImGui.Spacing();
        this.DrawAnimusBookPlanner();
    ImGui.Spacing();
    this.DrawAnimusAutomationControlPanel(compact: false);
        ImGui.Spacing();

        if (this.BeginCollapsiblePanel("iFateManualRelics", "Other relic campaigns", new Vector2(0f, this.configuration.CompactWindow ? 210f : 250f)))
        {
        ImGui.TextWrapped("These campaigns are still tracked in iFate, but they are not inventory-backed scans, so update them manually from your actual quest progress.");
        ImGui.Spacing();

        foreach (var campaign in FateContentCatalog.CampaignSummaries().Where(campaign => campaign.CampaignKey is "resistance_for_want" or "resistance_remembers"))
        {
            var progress = this.GetCampaignProgress(campaign);
            ImGui.PushID("manual-" + campaign.CampaignKey);
            ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), campaign.Title);
            ImGui.TextWrapped(campaign.Detail);
            ImGui.ProgressBar(progress.Ratio, new Vector2(-1f, 0f), $"{progress.Current}/{progress.Target}");
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), progress.ProgressLabel);
            ImGui.Spacing();
            ImGui.PopID();
        }

            EndCollapsiblePanel();
        }

        // Detected completions (from chat logs or heuristics)
        var pending = this.configuration.FateCompletions.Where(c => !c.Applied).ToList();
        if (pending.Count > 0)
        {
            ImGui.Spacing();
            ImGui.TextColored(new Vector4(0.95f, 0.82f, 0.42f, 1f), "Detected FATE completions");
            ImGui.TextWrapped("This is the completion inbox. iFate detected FATE clears from logs or disappearance heuristics and queued them here for campaign progress handling, selected Animus-book FATE credit, or both.");
            ImGui.Spacing();

            var entries = FateContentCatalog.AllEntries()
                .GroupBy(e => e.ProgressKey)
                .Select(g => g.First())
                .OrderBy(e => e.Title)
                .ToList();
            var entryLabels = entries.Select(e => $"{e.Title} ({e.ZoneName}) [{e.ProgressKey}]").ToArray();
            var pendingGroups = pending
                .GroupBy(rec => string.IsNullOrWhiteSpace(rec.Key) ? $"{rec.Name}:{rec.CompletedUtc:O}" : rec.Key, StringComparer.OrdinalIgnoreCase)
                .Select(group => new
                {
                    GroupKey = group.Key,
                    Records = group.OrderByDescending(rec => rec.CompletedUtc).ToList(),
                    Representative = group.OrderByDescending(rec => rec.CompletedUtc).First(),
                })
                .OrderByDescending(group => group.Representative.CompletedUtc)
                .ToList();
            var unmatchedGroupKeys = pendingGroups
                .Where(group => !group.Records.Any(this.IsReadyDetectedCompletion))
                .Select(group => group.GroupKey)
                .ToArray();

            // Controls: apply all ready completions and tracking option
            var readyCountPreview = pending.Count(this.IsReadyDetectedCompletion);
            if (ImGui.SmallButton("Apply All Ready"))
            {
                try
                {
                    if (readyCountPreview == 0)
                    {
                        this.pluginLog?.Information("No ready completions to apply.");
                    }
                    else if (this.configuration.ConfirmBeforeBulkApply)
                    {
                        this.showBulkApplyConfirmUi = true;
                        this.pendingBulkApplyCountForConfirm = readyCountPreview;
                    }
                    else
                    {
                        this.ApplyAllPendingCompletions(this.configuration.AutoTrackOnApply);
                    }
                }
                catch (Exception ex)
                {
                    this.pluginLog?.Warning(ex, "ApplyAllPendingCompletions threw from UI");
                }
            }
            ImGui.SameLine();
            var trackOnApply = this.configuration.AutoTrackOnApply;
            if (ImGui.Checkbox("Track campaign when applying", ref trackOnApply))
            {
                this.configuration.AutoTrackOnApply = trackOnApply;
                this.configuration.Save();
            }
            ImGui.SameLine();
            if (ImGui.SmallButton("Ignore unmatched") && unmatchedGroupKeys.Length > 0)
            {
                foreach (var groupKey in unmatchedGroupKeys)
                {
                    var groupRecords = pendingGroups.First(group => group.GroupKey == groupKey).Records;
                    this.IgnoreDetectedCompletionGroup(groupRecords);
                }
            }

            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), $"Queued detections: {pending.Count} event(s) across {pendingGroups.Count} distinct FATEs. Unmatched inbox groups: {unmatchedGroupKeys.Length}.");

            ImGui.Spacing();

            // Inline confirmation UI (if requested)
            if (this.showBulkApplyConfirmUi)
            {
                ImGui.Text($"Apply {this.pendingBulkApplyCountForConfirm} ready completion(s)?");
                var dontAsk = !this.configuration.ConfirmBeforeBulkApply;
                if (ImGui.Checkbox("Don't ask again", ref dontAsk))
                {
                    this.configuration.ConfirmBeforeBulkApply = !dontAsk;
                    this.configuration.Save();
                }

                ImGui.SameLine();
                if (ImGui.SmallButton("Confirm"))
                {
                    try
                    {
                        this.ApplyAllPendingCompletions(this.configuration.AutoTrackOnApply);
                    }
                    catch (Exception ex)
                    {
                        this.pluginLog?.Warning(ex, "ApplyAllPendingCompletions threw from Confirm");
                    }

                    this.showBulkApplyConfirmUi = false;
                }

                ImGui.SameLine();
                if (ImGui.SmallButton("Cancel"))
                {
                    this.showBulkApplyConfirmUi = false;
                }

                ImGui.Spacing();
            }

            // Undo control for last bulk apply
            if ((this.lastBulkApplySnapshot is not null && this.lastBulkApplySnapshot.Count > 0)
                || (this.lastBulkApplyAnimusSnapshot is not null && this.lastBulkApplyAnimusSnapshot.Count > 0))
            {
                var lastBulkApplyChangeCount = (this.lastBulkApplySnapshot?.Count ?? 0) + (this.lastBulkApplyAnimusSnapshot?.Count ?? 0);
                ImGui.TextColored(new Vector4(0.84f, 0.76f, 0.50f, 1f), $"Last bulk apply: {lastBulkApplyChangeCount} change(s) at {this.lastBulkApplyUtc.ToLocalTime():t}");
                if (ImGui.SmallButton("Undo last bulk apply"))
                {
                    try
                    {
                        this.UndoLastBulkApply();
                    }
                    catch (Exception ex)
                    {
                        this.pluginLog?.Warning(ex, "UndoLastBulkApply threw from UI");
                    }
                }

                ImGui.Spacing();
            }

            for (int i = 0; i < pendingGroups.Count; ++i)
            {
                var group = pendingGroups[i];
                var rec = group.Representative;
                var occurrenceCount = group.Records.Count;
                var autoMap = this.MapCompletionToEntry(rec);
                var hasAnimusCredit = this.TryResolveSelectedAnimusFateObjective(rec.Name, out var animusBook, out var animusObjective);
                ImGui.PushID(group.GroupKey);
                ImGui.TextUnformatted(rec.Name.Length > 120 ? rec.Name.Substring(0, 120) : rec.Name);
                if (occurrenceCount > 1)
                {
                    ImGui.SameLine();
                    ImGui.TextColored(new Vector4(0.95f, 0.78f, 0.34f, 1f), $"x{occurrenceCount}");
                }
                var statusLabel = autoMap is not null && hasAnimusCredit
                    ? $"Ready: {autoMap.Title} + {animusObjective.Title} [{animusBook.Title}]"
                    : autoMap is not null
                        ? $"Campaign: {autoMap.Title}"
                        : hasAnimusCredit
                            ? $"Book: {animusObjective.Title} [{animusBook.Title}]"
                            : "No automatic ready target";
                ImGui.SameLine();
                ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), statusLabel);
                if (autoMap is not null || hasAnimusCredit)
                {
                    ImGui.SameLine();
                    var applyLabel = autoMap is not null && hasAnimusCredit
                        ? "Apply both"
                        : autoMap is not null
                            ? "Apply campaign"
                            : "Apply book";
                    if (ImGui.SmallButton(applyLabel))
                    {
                        try
                        {
                            this.ApplyDetectedCompletionGroup(group.Records, autoMap, this.configuration.AutoTrackOnApply);
                        }
                        catch (Exception ex)
                        {
                            this.pluginLog?.Warning(ex, "Failed to apply detected completion {Key}", rec.Key);
                        }
                    }
                }

                ImGui.SameLine();
                if (ImGui.SmallButton("Ignore"))
                {
                    this.IgnoreDetectedCompletionGroup(group.Records);
                }

                if (autoMap is null)
                {
                    ImGui.SameLine();
                    var manualMapOpen = this.expandedManualCompletionEditors.Contains(group.GroupKey);
                    if (ImGui.SmallButton(manualMapOpen ? "Hide manual map" : "Manual map"))
                    {
                        if (manualMapOpen)
                        {
                            this.expandedManualCompletionEditors.Remove(group.GroupKey);
                        }
                        else
                        {
                            this.expandedManualCompletionEditors.Add(group.GroupKey);
                        }
                    }
                }

                ImGui.Spacing();

                if (autoMap is null && this.expandedManualCompletionEditors.Contains(group.GroupKey))
                {
                    if (entryLabels.Length > 0)
                    {
                        if (!this.manualCompletionSelection.TryGetValue(group.GroupKey, out var sel)) sel = 0;
                        if (ImGui.Combo("Manual map", ref sel, entryLabels, entryLabels.Length))
                        {
                            this.manualCompletionSelection[group.GroupKey] = sel;
                        }

                        ImGui.SameLine();
                        if (ImGui.SmallButton("Apply Manual"))
                        {
                            try
                            {
                                var entry = entries[Math.Clamp(this.manualCompletionSelection.GetValueOrDefault(group.GroupKey, 0), 0, entries.Count - 1)];
                                this.ApplyDetectedCompletionGroup(group.Records, entry, this.configuration.AutoTrackOnApply);
                            }
                            catch (Exception ex)
                            {
                                this.pluginLog?.Warning(ex, "Failed to manually apply completion {Key}", rec.Key);
                            }
                        }
                    }
                }

                ImGui.PopID();
            }
        }
    }

    private void ApplyDetectedCompletionGroup(IReadOnlyList<FateCompletionRecord> records, FateZoneContentEntry? entry, bool trackCampaign)
    {
        if (records.Count == 0)
        {
            return;
        }

        try
        {
            var animusPlan = this.BuildSelectedAnimusFateCreditPlan(records);
            if (entry is null && animusPlan.Count == 0)
            {
                return;
            }

            if (entry is not null)
            {
                this.AdjustProgress(entry, records.Count);
                if (trackCampaign)
                {
                    this.TrackCampaignForEntry(entry);
                }
            }

            var animusCredits = animusPlan.Count > 0
                ? this.ApplySelectedAnimusBookFateCredits(records)
                : default;

            foreach (var record in records)
            {
                record.Applied = true;
            }

            this.configuration.Save();
            this.pluginLog?.Information(
                "Applied {Count} detected completion(s) for {Key} (progressKey={ProgressKey}, track={Track}, animusObjectives={AnimusObjectives})",
                records.Count,
                records[0].Key,
                entry?.ProgressKey ?? string.Empty,
                trackCampaign,
                animusCredits.ObjectiveCount);
            this.ShowToast(
                entry is not null && animusCredits.ObjectiveCount > 0
                    ? $"Applied {records.Count} completion(s) to {entry.Title} and {animusCredits.ObjectiveCount} book objective(s)"
                    : entry is not null
                        ? $"Applied {records.Count} completion(s) to {entry.Title}"
                        : $"Applied {animusCredits.ObjectiveCount} book objective(s)",
                2200);
        }
        catch (Exception ex)
        {
            this.pluginLog?.Warning(ex, "ApplyDetectedCompletionGroup threw for {Key}", records[0].Key);
        }
    }

    private void IgnoreDetectedCompletionGroup(IReadOnlyList<FateCompletionRecord> records)
    {
        if (records.Count == 0)
        {
            return;
        }

        foreach (var record in records)
        {
            record.Applied = true;
        }

        this.configuration.Save();
    }

    private void DrawRelicInventoryCampaignCard(string campaignKey, string title, string description)
    {
        var campaign = FateContentCatalog.CampaignSummaries().First(summary => summary.CampaignKey == campaignKey);
        var entries = FateContentCatalog.ForCampaign(campaignKey)
            .GroupBy(entry => entry.ProgressKey)
            .Select(group => group.First())
            .OrderBy(entry => entry.Title)
            .ToArray();

        var progress = this.GetCampaignProgress(campaign);
        if (!this.BeginCollapsiblePanel($"RelicCampaign::{campaignKey}", title, new Vector2(0f, this.configuration.CompactWindow ? 268f : 318f)))
        {
            return;
        }

        ImGui.TextWrapped(description);
        ImGui.ProgressBar(progress.Ratio, new Vector2(-1f, 0f), $"{progress.Current}/{progress.Target}");
        ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), progress.ProgressLabel);
        ImGui.Spacing();

        foreach (var entry in entries)
        {
            var state = this.EnsureProgressState(entry);
            var detected = this.relicInventoryScanCounts.GetValueOrDefault(entry.ProgressKey);
            var clamped = Math.Clamp(detected, 0, entry.TargetCount);
            var remaining = Math.Max(entry.TargetCount - clamped, 0);
            var statusColor = remaining == 0 ? new Vector4(0.44f, 0.86f, 0.58f, 1f) : new Vector4(0.84f, 0.76f, 0.50f, 1f);
            var zoneText = this.BuildProgressSourcesLabel(entry.ProgressKey);

            ImGui.PushID(entry.ProgressKey);
            ImGui.TextColored(statusColor, entry.Title);
            ImGui.ProgressBar(this.GetProgressRatio(clamped, entry.TargetCount), new Vector2(-1f, 0f), $"{clamped}/{entry.TargetCount} {entry.UnitLabel}");
            ImGui.TextColored(new Vector4(0.68f, 0.68f, 0.74f, 1f), remaining == 0 ? "Already covered in inventory." : $"Need {remaining} more.");
            ImGui.TextWrapped($"Sources: {zoneText}");
            ImGui.Spacing();

            var trackLabel = state.IsTracked ? "Untrack" : "Track";
            if (ImGui.SmallButton(trackLabel))
            {
                state.IsTracked = !state.IsTracked;
                state.UpdatedUtc = DateTime.UtcNow;
                this.configuration.Save();
            }

            ImGui.PopID();
        }

        EndCollapsiblePanel();
    }

    private string BuildProgressSourcesLabel(string progressKey)
    {
        if (this.progressSourcesByKey.TryGetValue(progressKey, out var cachedLabel))
        {
            return cachedLabel;
        }

        var zones = FateContentCatalog.AllEntries()
            .Where(entry => entry.ProgressKey == progressKey)
            .Select(entry => entry.ZoneName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var label = zones.Length > 0 ? string.Join(" / ", zones) : "No known source zone";
        this.progressSourcesByKey[progressKey] = label;
        return label;
    }

    private void SyncInventoryProgress()
    {
        if (!this.clientState.IsLoggedIn)
        {
            return;
        }

        if ((DateTime.UtcNow - this.lastRelicInventorySyncUtc).TotalSeconds < 2.0)
        {
            return;
        }

        this.lastRelicInventorySyncUtc = DateTime.UtcNow;
        var counts = this.ScanRelevantInventoryCounts();
        var detectedActiveBooks = this.ScanDetectedActiveAnimusBooks();
        this.detectedActiveAnimusBooks = detectedActiveBooks;
        this.relicInventoryScanCounts.Clear();
        foreach (var kvp in counts)
        {
            this.relicInventoryScanCounts[kvp.Key] = kvp.Value;
        }

        var changed = false;
        foreach (var entry in this.GetInventoryBackedProgressEntries())
        {
            var state = this.EnsureProgressState(entry);
            var scannedCount = Math.Clamp(counts.GetValueOrDefault(entry.ProgressKey), 0, entry.TargetCount);
            if (state.Current == scannedCount && state.Target == entry.TargetCount && state.CampaignKey == entry.CampaignKey && state.Label == entry.Title)
            {
                continue;
            }

            state.Current = scannedCount;
            state.Target = entry.TargetCount;
            state.CampaignKey = entry.CampaignKey;
            state.Label = entry.Title;
            state.UpdatedUtc = DateTime.UtcNow;
            changed = true;
        }

        var autoDetectedBookKey = detectedActiveBooks.Count == 1
            ? detectedActiveBooks[0].Book.BookKey
            : null;
        var currentSelectedBookKey = this.configuration.SelectedAnimusBookKey?.Trim() ?? string.Empty;
        var shouldAutoUpdateSelectedBook = !string.IsNullOrWhiteSpace(autoDetectedBookKey)
            && (string.IsNullOrWhiteSpace(currentSelectedBookKey)
                || string.Equals(currentSelectedBookKey, this.lastAutoDetectedAnimusBookKey, StringComparison.OrdinalIgnoreCase));
        if (shouldAutoUpdateSelectedBook
            && !string.Equals(currentSelectedBookKey, autoDetectedBookKey, StringComparison.OrdinalIgnoreCase))
        {
            var resolvedAutoDetectedBookKey = autoDetectedBookKey!;
            this.configuration.SelectedAnimusBookKey = resolvedAutoDetectedBookKey;
            changed = true;
            this.pluginLog?.Information("Detected active Animus book {BookKey} in inventory and updated the selected planner book.", resolvedAutoDetectedBookKey);
        }

        this.lastAutoDetectedAnimusBookKey = autoDetectedBookKey;

        if (changed)
        {
            this.configuration.Save();
        }
    }

    private Dictionary<string, int> ScanRelevantInventoryCounts()
    {
        var counts = InventoryAliasesByProgressKey.Keys.ToDictionary(key => key, _ => 0, StringComparer.OrdinalIgnoreCase);
        var trackedIds = this.ResolveTrackedInventoryItemIds();
        if (trackedIds.Count == 0)
        {
            return counts;
        }

        var byItemId = trackedIds
            .GroupBy(kvp => kvp.Value)
            .ToDictionary(group => group.Key, group => group.Select(kvp => kvp.Key).ToArray());

        foreach (var container in TrackedInventoryContainers)
        {
            foreach (var item in this.gameInventory.GetInventoryItems(container))
            {
                var progressKeys = this.ResolveMatchedInventoryKeys(item, byItemId);
                if (progressKeys.Count == 0)
                {
                    continue;
                }

                foreach (var progressKey in progressKeys)
                {
                    counts[progressKey] += (int)item.Quantity;
                }
            }
        }

        return counts;
    }

    private Dictionary<string, uint> ResolveTrackedInventoryItemIds()
    {
        if (this.trackedInventoryItemIds is not null)
        {
            return this.trackedInventoryItemIds;
        }

        var aliases = InventoryAliasesByProgressKey
            .SelectMany(kvp => kvp.Value.Select(alias => new KeyValuePair<string, string>(NormalizeLookupText(alias), kvp.Key)))
            .GroupBy(kvp => kvp.Key)
            .ToDictionary(group => group.Key, group => group.Select(kvp => kvp.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), StringComparer.OrdinalIgnoreCase);

        var found = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        var itemSheet = this.dataManager.GetExcelSheet<Item>();
        if (itemSheet is null)
        {
            this.trackedInventoryItemIds = found;
            return found;
        }

        foreach (var item in itemSheet)
        {
            if (item.RowId == 0)
            {
                continue;
            }

            var name = NormalizeLookupText(item.Name.ToString());
            if (string.IsNullOrEmpty(name) || !aliases.TryGetValue(name, out var progressKeys))
            {
                continue;
            }

            foreach (var progressKey in progressKeys)
            {
                found.TryAdd(progressKey, item.RowId);
            }
        }

        this.trackedInventoryItemIds = found;
        return found;
    }

    private IReadOnlyList<DetectedAnimusBookInventoryState> GetDetectedActiveAnimusBooks()
        => this.detectedActiveAnimusBooks;

    private IReadOnlyList<DetectedAnimusBookInventoryState> ScanDetectedActiveAnimusBooks()
    {
        var detected = new Dictionary<string, (AnimusBookDefinition Book, int Quantity, HashSet<string> Sources)>(StringComparer.OrdinalIgnoreCase);
        foreach (var container in TrackedInventoryContainers)
        {
            foreach (var item in this.gameInventory.GetInventoryItems(container))
            {
                if (!this.TryResolveAnimusBookFromInventoryItem(item, out var book))
                {
                    continue;
                }

                var sourceLabel = GetInventoryContainerLabel(container);
                if (!detected.TryGetValue(book.BookKey, out var existing))
                {
                    detected[book.BookKey] = (book, (int)item.Quantity, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { sourceLabel });
                    continue;
                }

                existing.Quantity += (int)item.Quantity;
                existing.Sources.Add(sourceLabel);
                detected[book.BookKey] = existing;
            }
        }

        return detected.Values
            .Select(entry => new DetectedAnimusBookInventoryState(entry.Book, entry.Quantity, string.Join(", ", entry.Sources.OrderBy(source => source, StringComparer.OrdinalIgnoreCase))))
            .OrderBy(entry => entry.Book.SortOrder)
            .ToArray();
    }

    private bool TryResolveAnimusBookFromInventoryItem(GameInventoryItem item, out AnimusBookDefinition book)
    {
        var animusEventItemsByRowId = this.ResolveAnimusBookEventItemsByRowId();
        foreach (var candidateId in EnumerateComparableInventoryItemIds(item))
        {
            if (animusEventItemsByRowId.TryGetValue(candidateId, out var exactBook)
                && exactBook is not null)
            {
                book = exactBook;
                return true;
            }

            var candidateNames = this.ResolveInventoryItemDisplayNames(candidateId);
            if (candidateNames.Count == 0)
            {
                continue;
            }

            foreach (var candidateName in candidateNames)
            {
                book = AnimusBookCatalog.AllBooks().FirstOrDefault(candidate => string.Equals(NormalizeLookupText(candidate.Title), candidateName, StringComparison.OrdinalIgnoreCase))!;
                if (book is not null)
                {
                    return true;
                }
            }
        }

        book = null!;
        return false;
    }

    private Dictionary<uint, AnimusBookDefinition> ResolveAnimusBookEventItemsByRowId()
    {
        if (this.animusBookEventItemsByRowId is not null)
        {
            return this.animusBookEventItemsByRowId;
        }

        var aliases = AnimusBookCatalog.AllBooks()
            .GroupBy(book => NormalizeLookupText(book.Title), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(book => book.SortOrder).First(),
                StringComparer.OrdinalIgnoreCase);

        var found = new Dictionary<uint, AnimusBookDefinition>();
        var eventItemSheet = this.dataManager.GetExcelSheet<EventItem>();
        if (eventItemSheet is null)
        {
            this.animusBookEventItemsByRowId = found;
            return found;
        }

        foreach (var eventItem in eventItemSheet)
        {
            if (eventItem.RowId == 0)
            {
                continue;
            }

            var normalizedName = NormalizeLookupText(eventItem.Name.ToString());
            if (string.IsNullOrEmpty(normalizedName) || !aliases.TryGetValue(normalizedName, out var book))
            {
                continue;
            }

            found.TryAdd(eventItem.RowId, book);
        }

        this.animusBookEventItemsByRowId = found;
        return found;
    }

    private IReadOnlyList<string> ResolveInventoryItemDisplayNames(uint rowId)
    {
        var normalizedRowId = NormalizeInventoryItemRowId(rowId);
        if (normalizedRowId == 0)
        {
            return [];
        }

        var itemSheet = this.dataManager.GetExcelSheet<Item>();
        var eventItemSheet = this.dataManager.GetExcelSheet<EventItem>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (itemSheet is not null)
        {
            try
            {
                var item = itemSheet.GetRow(normalizedRowId);
                if (item.RowId != 0)
                {
                    var itemName = NormalizeLookupText(item.Name.ToString());
                    if (!string.IsNullOrEmpty(itemName))
                    {
                        names.Add(itemName);
                    }
                }
            }
            catch (ArgumentOutOfRangeException)
            {
            }
        }

        if (eventItemSheet is not null)
        {
            try
            {
                var eventItem = eventItemSheet.GetRow(normalizedRowId);
                if (eventItem.RowId != 0)
                {
                    var eventItemName = NormalizeLookupText(eventItem.Name.ToString());
                    if (!string.IsNullOrEmpty(eventItemName))
                    {
                        names.Add(eventItemName);
                    }
                }
            }
            catch (ArgumentOutOfRangeException)
            {
            }
        }

        return names.ToArray();
    }

    private IReadOnlyList<T> ResolveMatchedInventoryKeys<T>(GameInventoryItem item, IReadOnlyDictionary<uint, T[]> byItemId)
    {
        List<T>? matches = null;
        var seenIds = new HashSet<uint>();

        foreach (var candidateId in EnumerateComparableInventoryItemIds(item))
        {
            if (!seenIds.Add(candidateId) || !byItemId.TryGetValue(candidateId, out var resolvedMatches))
            {
                continue;
            }

            matches ??= [];
            foreach (var match in resolvedMatches)
            {
                matches.Add(match);
            }
        }

        return matches ?? [];
    }

    private IReadOnlyList<FateZoneContentEntry> GetInventoryBackedProgressEntries()
    {
        if (this.inventoryBackedProgressEntries is not null)
        {
            return this.inventoryBackedProgressEntries;
        }

        this.inventoryBackedProgressEntries = FateContentCatalog.AllEntries()
            .Where(entry => entry.CampaignKey is "arr_atma" or "phantom_penumbrae")
            .GroupBy(entry => entry.ProgressKey)
            .Select(group => group.First())
            .ToArray();
        return this.inventoryBackedProgressEntries;
    }

    private string ExtractSheetText(object row, params string[] propertyNames)
    {
        foreach (var propertyName in propertyNames)
        {
            var property = row.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public);
            if (property?.GetValue(row) is not { } value)
            {
                continue;
            }

            var text = value.ToString()?.Trim() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }
        }

        return string.Empty;
    }

    private static string NormalizeLookupText(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return value
            .Trim()
            .ToLowerInvariant()
            .Replace("-", " ")
            .Replace("'", string.Empty)
            .Replace("’", string.Empty)
            .Replace("  ", " ");
    }

    private static IEnumerable<uint> EnumerateComparableInventoryItemIds(GameInventoryItem item)
    {
        if (item.BaseItemId != 0)
        {
            yield return item.BaseItemId;
            var normalizedBaseItemId = NormalizeInventoryItemRowId(item.BaseItemId);
            if (normalizedBaseItemId != 0 && normalizedBaseItemId != item.BaseItemId)
            {
                yield return normalizedBaseItemId;
            }
        }

        if (item.ItemId != 0)
        {
            yield return item.ItemId;
            var normalizedItemId = NormalizeInventoryItemRowId(item.ItemId);
            if (normalizedItemId != 0 && normalizedItemId != item.ItemId)
            {
                yield return normalizedItemId;
            }
        }
    }

    private static uint NormalizeInventoryItemRowId(uint itemId)
    {
        while (itemId >= 1_000_000)
        {
            itemId -= 1_000_000;
        }

        while (itemId >= 500_000)
        {
            itemId -= 500_000;
        }

        return itemId;
    }

    private static string GetInventoryContainerLabel(GameInventoryType container)
        => container switch
        {
            GameInventoryType.Inventory1 or GameInventoryType.Inventory2 or GameInventoryType.Inventory3 or GameInventoryType.Inventory4 => "Inventory",
            GameInventoryType.KeyItems => "Key Items",
            GameInventoryType.SaddleBag1 or GameInventoryType.SaddleBag2 => "Saddlebag",
            GameInventoryType.PremiumSaddleBag1 or GameInventoryType.PremiumSaddleBag2 => "Premium Saddlebag",
            _ => container.ToString(),
        };

    private readonly record struct DetectedAnimusBookInventoryState(AnimusBookDefinition Book, int Quantity, string SourceLabel);
}
