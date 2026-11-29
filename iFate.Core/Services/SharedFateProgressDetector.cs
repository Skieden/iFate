namespace iFate.Services;

public static class SharedFateProgressDetector
{
    private static bool IsComplete(string text)
        => text.Trim().TrimEnd('.', '!').Equals("complete", StringComparison.OrdinalIgnoreCase)
            || text.Trim().TrimEnd('.', '!').Equals("completed", StringComparison.OrdinalIgnoreCase);
    public sealed record PositionedText(float X, float Y, string Text);

    public static IReadOnlySet<string> FindCompletedZones(
        IReadOnlyList<PositionedText> textNodes,
        IReadOnlyCollection<string> knownZoneNames)
    {
        var zones = textNodes
            .Select(node => (Node: node, Zone: knownZoneNames.FirstOrDefault(name => node.Text.Contains(name, StringComparison.OrdinalIgnoreCase))))
            .Where(match => match.Zone is not null)
            .ToList();
        var statuses = textNodes
            .Where(node => node.Text.Contains("complete", StringComparison.OrdinalIgnoreCase)
                || node.Text.Contains("not yet ready", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var completed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var rowStarts = zones.Select(zone => zone.Node.Y).Distinct().Order().ToList();
        for (var rowIndex = 0; rowIndex < rowStarts.Count; rowIndex++)
        {
            var rowY = rowStarts[rowIndex];
            var nextRowY = rowIndex + 1 < rowStarts.Count ? rowStarts[rowIndex + 1] : float.MaxValue;
            var rowZones = zones.Where(zone => Math.Abs(zone.Node.Y - rowY) < 4f).OrderBy(zone => zone.Node.X).ToList();
            var rowStatuses = statuses
                .Where(status => status.Y >= rowY && status.Y < nextRowY)
                .OrderBy(status => status.X)
                .ToList();

            for (var index = 0; index < Math.Min(rowZones.Count, rowStatuses.Count); index++)
            {
                if (IsComplete(rowStatuses[index].Text))
                {
                    completed.Add(rowZones[index].Zone!);
                }
            }
        }

        return completed;
    }

    public static IReadOnlySet<string> FindCompletedZones(
        IReadOnlyList<string> addonValues,
        IReadOnlyCollection<string> knownZoneNames)
    {
        var completed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < addonValues.Count; index++)
        {
            var zone = knownZoneNames.FirstOrDefault(name =>
                addonValues[index].Contains(name, StringComparison.OrdinalIgnoreCase));
            if (zone is null)
            {
                continue;
            }

            var end = Math.Min(addonValues.Count, index + 16);
            for (var next = index + 1; next < end; next++)
            {
                if (knownZoneNames.Any(name => addonValues[next].Contains(name, StringComparison.OrdinalIgnoreCase)))
                {
                    break;
                }

                if (IsComplete(addonValues[next]))
                {
                    completed.Add(zone);
                    break;
                }
            }
        }

        return completed;
    }
}
