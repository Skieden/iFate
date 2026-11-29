using iFate.Services;
using iFate.Content;

namespace iFate.Windows;

public sealed partial class MainWindow
{

    private void TrySyncSharedFateProgressFromGameUi()
    {
        var addonAddress = this.gameGui.GetAddonByName("FateProgress", 1);
        if (addonAddress == nint.Zero || !AddonInterop.IsAddonFullyLoadedAndReady(addonAddress))
        {
            return;
        }

        var sharedFateEntries = FateContentCatalog.AllEntries()
            .Where(entry => entry.CampaignKey.StartsWith("shared_fate_", StringComparison.Ordinal))
            .ToList();
        var textNodes = AddonInterop.ReadAllVisibleTextNodes(addonAddress);
        var completedZones = textNodes.Count > 0
            ? SharedFateProgressDetector.FindCompletedZones(textNodes, sharedFateEntries.Select(entry => entry.ZoneName).ToArray())
            : SharedFateProgressDetector.FindCompletedZones(
                AddonInterop.ReadAllAddonStrings(addonAddress),
                sharedFateEntries.Select(entry => entry.ZoneName).ToArray());

        foreach (var entry in sharedFateEntries.Where(entry => completedZones.Contains(entry.ZoneName)))
        {
            var state = this.EnsureProgressState(entry);
            if (state.Current >= entry.TargetCount)
            {
                continue;
            }

            using var activity = this.PushActivityContext(ActivityJournalOrigin.Automated, "Shared FATE sync");
            this.SetProgress(entry, entry.TargetCount);
            this.pluginLog?.Information(
                "Imported completed Shared FATE progress from game UI: {Zone} ({Count} gold FATEs)",
                entry.ZoneName,
                entry.TargetCount);
        }
    }
}

