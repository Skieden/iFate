using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private FateRewardObserver? nativeRewardObserver;
    internal void BindNativeFateRewards(FateRewardObserver observer) => this.nativeRewardObserver = observer;
    internal void RecordNativeFateReward(NativeFateReward reward)
    {
        if (reward.Character != this.playerState.ContentId) return;
        var key = $"{reward.Zone}:fate:{reward.FateId}";
        var known = this.cachedAllFates.Concat(this.lastSeenFates.Values).FirstOrDefault(f => f.Key.EndsWith($":fate:{reward.FateId}", StringComparison.Ordinal));
        var zone = known?.TerritoryTypeRowId ?? reward.Zone;
        key = known?.Key ?? $"{zone}:fate:{reward.FateId}";
        var name = known?.Name ?? (string.IsNullOrWhiteSpace(reward.Name)
            ? this.dataManager.GetExcelSheet<Lumina.Excel.Sheets.Fate>().GetRowOrDefault(reward.FateId)?.Name.ToString() ?? $"FATE {reward.FateId}"
            : reward.Name);
        this.farmingRanks?.Invalidate(zone);
        var recent = this.configuration.FateCompletions.Where(r => r.Key == key && Math.Abs((reward.ReceivedUtc - r.CompletedUtc).TotalSeconds) < 60)
            .OrderByDescending(r => r.CompletedUtc).FirstOrDefault();
        var isNew = recent is null;
        var record = recent ?? new FateCompletionRecord { Key = key, Name = name, TerritoryTypeRowId = zone,
            CompletedUtc = reward.ReceivedUtc };
        var previousRating = record.Rating;
        var previousSource = record.DetectionSource;
        record.Rating = FateCompletionRating.Gold;
        record.DetectionSource = "Native FATE reward";
        if (isNew) this.configuration.FateCompletions.Add(record);
        try { this.configuration.Save(); }
        catch
        {
            if (isNew) this.configuration.FateCompletions.Remove(record);
            else { record.Rating = previousRating; record.DetectionSource = previousSource; }
            throw;
        }
        // Session accounting is idempotent for the preserved completion timestamp on receipt retry.
        this.OnFarmingGoldCompletion(record);
        if (isNew)
        {
            // Optional travel/learning cleanup cannot revoke the already saved authoritative gold record.
            try { this.HandleDetectedFateCompletion(record); }
            catch (Exception ex) { this.pluginLog.Warning(ex, "Gold completion saved; follow-up automation cleanup failed."); }
        }
    }
}
