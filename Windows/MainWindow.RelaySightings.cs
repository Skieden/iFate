using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private static readonly Regex SonarRelayProgressRegex = new(@"(?<progress>\d{1,3})%\s+with\s+(?<time>[^\)]+?)\s+remaining", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private void OnChatMessageHandled(IHandleableChatMessage chatMessage)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(chatMessage.Sender.TextValue)) this.TryRecordLiveGoldFateCompletion(chatMessage.Message);
            this.TryIngestSonarRelayMessage(chatMessage.Sender, chatMessage.Message);
        }
        catch (Exception ex)
        {
            this.ReportRuntimeWarning("Relay", "Failed to process a live Sonar fate relay message.", ex);
        }
    }

    private void TryRecordLiveGoldFateCompletion(SeString message)
    {
        var messageText = message.TextValue?.Trim() ?? string.Empty;
        if (!GoldFateCompletionDetector.IsGoldCompletionMessage(messageText))
        {
            return;
        }

        var completedFate = this.ResolveGoldCompletionFate(messageText);
        if (completedFate is null)
        {
            this.pluginLog?.Warning("Observed a gold FATE rating but could not associate it with a live or active FATE: {Message}", messageText);
            return;
        }

        this.farmingRanks?.Invalidate(completedFate.TerritoryTypeRowId);
        var now = DateTime.UtcNow;
        var recentRecord = this.configuration.FateCompletions
            .Where(record => string.Equals(record.Key, completedFate.Key, StringComparison.Ordinal)
                && Math.Abs((now - record.CompletedUtc).TotalMinutes) < 2d)
            .OrderByDescending(record => record.CompletedUtc)
            .FirstOrDefault();
        if (recentRecord?.Rating == FateCompletionRating.Gold)
        {
            return;
        }

        if (recentRecord is not null)
        {
            recentRecord.Rating = FateCompletionRating.Gold;
            this.OnFarmingGoldCompletion(recentRecord);
            recentRecord.DetectionSource = "Dalamud live chat";
            this.configuration.Save();
            this.RecordAutomatedActivity(
                "Completions",
                "Confirmed gold FATE completion",
                $"Upgraded existing completion; source=live chat; rating=Gold; {recentRecord.Name}",
                recentRecord.Key,
                recentRecord.Name);
            this.pluginLog?.Information("Confirmed existing FATE completion as gold: {Name} ({Key})", recentRecord.Name, recentRecord.Key);
            return;
        }

        var completion = new FateCompletionRecord
        {
            Key = completedFate.Key,
            Name = completedFate.Name,
            TerritoryTypeRowId = completedFate.TerritoryTypeRowId,
            CompletedUtc = now,
            Rating = FateCompletionRating.Gold,
            DetectionSource = "Dalamud live chat",
        };
        this.configuration.FateCompletions.Add(completion);
        this.configuration.Save();
        this.RecordAutomatedActivity(
            "Completions",
            "Stored gold FATE completion",
            $"Source=live chat; rating=Gold; {completion.Name}",
            completion.Key,
            completion.Name);
        this.pluginLog?.Information("Stored gold FATE completion: {Name} ({Key})", completion.Name, completion.Key);
        this.HandleDetectedFateCompletion(completion);
    }

    private FateViewModel? ResolveGoldCompletionFate(string messageText)
    {
        if (this.farmingCollectionRewardPending && DateTime.UtcNow < this.farmingCollectionRewardUntil && this.farmingCollectionSnapshot is not null) return this.farmingCollectionSnapshot;
        var namedMatch = this.cachedAllFates
            .Where(fate => !string.IsNullOrWhiteSpace(fate.Name)
                && messageText.Contains(fate.Name, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(fate => fate.Name.Length)
            .FirstOrDefault();
        if (namedMatch is not null)
        {
            return namedMatch;
        }

        var activeKey = this.activeFateInteraction?.FateKey ?? this.fateContext.ActiveInteraction?.FateKey;
        if (!string.IsNullOrWhiteSpace(activeKey))
        {
            var activeMatch = this.cachedAllFates.FirstOrDefault(fate => string.Equals(fate.Key, activeKey, StringComparison.Ordinal))
                ?? this.lastSeenFates.GetValueOrDefault(activeKey);
            if (activeMatch is not null)
            {
                return activeMatch;
            }
        }

        return this.cachedAllFates
            .Where(fate => fate.Distance <= 120f && fate.ProgressPercent >= 90f)
            .OrderBy(fate => fate.Distance)
            .ThenByDescending(fate => fate.ProgressPercent)
            .FirstOrDefault();
    }

    private void TryIngestSonarRelayMessage(SeString sender, SeString message)
    {
        if (!this.configuration.EnableSonarRelayIngestion)
        {
            return;
        }

        var senderText = sender.TextValue?.Trim() ?? string.Empty;
        var messageText = message.TextValue?.Trim() ?? string.Empty;
        if (!string.Equals(senderText, "Sonar", StringComparison.OrdinalIgnoreCase)
            && !messageText.StartsWith("FATE:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var mapLink = message.Payloads.OfType<MapLinkPayload>().FirstOrDefault();
        if (mapLink is null)
        {
            return;
        }

        var leadingText = new StringBuilder();
        var trailingText = new StringBuilder();
        var sawMapLink = false;
        foreach (var payload in message.Payloads)
        {
            if (payload is MapLinkPayload)
            {
                sawMapLink = true;
                continue;
            }

            if (payload is not TextPayload textPayload)
            {
                continue;
            }

            if (!sawMapLink)
            {
                leadingText.Append(textPayload.Text);
            }
            else
            {
                trailingText.Append(textPayload.Text);
            }
        }

        var fateName = leadingText
            .ToString()
            .Replace("FATE:", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Trim();
        if (string.IsNullOrWhiteSpace(fateName))
        {
            return;
        }

        var territoryTypeRowId = mapLink.TerritoryType.RowId;
        if (territoryTypeRowId == 0)
        {
            return;
        }

        var zoneName = !string.IsNullOrWhiteSpace(mapLink.PlaceName)
            ? mapLink.PlaceName
            : $"Territory {territoryTypeRowId}";
        var detailLabel = trailingText.ToString().Trim();
        ParseSonarRelayDetail(detailLabel, out var stateLabel, out var progressPercent, out var timeRemainingSeconds);

        this.Sightings.UpsertRelaySighting(
            fateName,
            territoryTypeRowId,
            zoneName,
            mapLink.Map.RowId,
            mapLink.XCoord,
            mapLink.YCoord,
            detailLabel,
            stateLabel,
            progressPercent,
            timeRemainingSeconds);
    }

    private static void ParseSonarRelayDetail(string detailLabel, out string stateLabel, out float progressPercent, out long timeRemainingSeconds)
    {
        stateLabel = "Relay";
        progressPercent = 0f;
        timeRemainingSeconds = 0;

        if (string.IsNullOrWhiteSpace(detailLabel))
        {
            return;
        }

        if (detailLabel.Contains("was just killed", StringComparison.OrdinalIgnoreCase))
        {
            stateLabel = "Completed";
            progressPercent = 100f;
            return;
        }

        if (detailLabel.Contains("preparation", StringComparison.OrdinalIgnoreCase))
        {
            stateLabel = "Preparation";
            return;
        }

        var match = SonarRelayProgressRegex.Match(detailLabel);
        if (!match.Success)
        {
            return;
        }

        if (float.TryParse(match.Groups["progress"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedProgress))
        {
            progressPercent = Math.Clamp(parsedProgress, 0f, 100f);
        }

        timeRemainingSeconds = ParseSonarRemainingTime(match.Groups["time"].Value);
        stateLabel = progressPercent >= 90f || timeRemainingSeconds <= 90
            ? "Closing"
            : "Running";
    }

    private static long ParseSonarRemainingTime(string label)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            return 0;
        }

        long totalSeconds = 0;
        var minuteMatch = Regex.Match(label, @"(?<value>\d+)m", RegexOptions.IgnoreCase);
        if (minuteMatch.Success && long.TryParse(minuteMatch.Groups["value"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes))
        {
            totalSeconds += minutes * 60;
        }

        var secondMatch = Regex.Match(label, @"(?<value>\d+)s", RegexOptions.IgnoreCase);
        if (secondMatch.Success && long.TryParse(secondMatch.Groups["value"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds))
        {
            totalSeconds += seconds;
        }

        return totalSeconds;
    }
}
