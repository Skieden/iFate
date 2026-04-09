using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private static readonly Regex SonarRelayProgressRegex = new(@"(?<progress>\d{1,3})%\s+with\s+(?<time>[^\)]+?)\s+remaining", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private void OnChatMessageHandled(XivChatType type, int timestamp, ref SeString sender, ref SeString message, ref bool isHandled)
    {
        try
        {
            this.TryIngestSonarRelayMessage(sender, message);
        }
        catch (Exception ex)
        {
            this.ReportRuntimeWarning("Relay", "Failed to process a live Sonar fate relay message.", ex);
        }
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

        this.UpsertRelaySighting(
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