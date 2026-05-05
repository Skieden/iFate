namespace iFate.Services.Combat;

internal sealed class CombatTelemetryDetailService
{
    public string ClassifyStopOutcome(string? statusMessage, bool clearInteraction)
    {
        var message = statusMessage?.Trim() ?? string.Empty;
        if (clearInteraction)
        {
            return "clear";
        }

        if (string.IsNullOrWhiteSpace(message))
        {
            return "release";
        }

        if (message.Contains("completed", StringComparison.OrdinalIgnoreCase)
            || message.Contains("complete", StringComparison.OrdinalIgnoreCase))
        {
            return "fate-complete";
        }

        if (message.Contains("failed", StringComparison.OrdinalIgnoreCase)
            || message.Contains("error", StringComparison.OrdinalIgnoreCase)
            || message.Contains("unavailable", StringComparison.OrdinalIgnoreCase))
        {
            return "failure-recovery";
        }

        if (message.Contains("switched", StringComparison.OrdinalIgnoreCase)
            || message.Contains("released", StringComparison.OrdinalIgnoreCase)
            || message.Contains("handoff", StringComparison.OrdinalIgnoreCase))
        {
            return "handoff-release";
        }

        if (message.Contains("force stop", StringComparison.OrdinalIgnoreCase))
        {
            return "manual-stop";
        }

        return "release";
    }

    public string BuildSessionDurationBucket(DateTime activatedUtc)
    {
        if (activatedUtc == DateTime.MinValue)
        {
            return "<unknown>";
        }

        var seconds = Math.Max(0d, (DateTime.UtcNow - activatedUtc).TotalSeconds);
        if (seconds < 10d) return "<10s";
        if (seconds < 30d) return "10-30s";
        if (seconds < 60d) return "30-60s";
        if (seconds < 180d) return "1-3m";
        return ">=3m";
    }

    public string BuildStopDetail(DateTime activatedUtc, bool clearInteraction, string? statusMessage)
    {
        var durationBucket = this.BuildSessionDurationBucket(activatedUtc);
        var reason = string.IsNullOrWhiteSpace(statusMessage)
            ? clearInteraction ? "clear" : "release"
            : statusMessage;
        var outcome = this.ClassifyStopOutcome(statusMessage, clearInteraction);
        return $"reason={reason};outcome={outcome};clear={clearInteraction};duration={durationBucket}";
    }
}