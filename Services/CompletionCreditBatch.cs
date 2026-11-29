namespace iFate.Services;

/// <summary>Commits completion credit and acknowledgement together, restoring memory on a failed save.</summary>
public static class CompletionCreditBatch
{
    public static void Commit(IReadOnlyList<(FateProgressState State, int Count, bool InventoryBacked)> updates,
        IReadOnlyList<FateCompletionRecord> completions, bool trackCampaign, DateTime now, Action persist)
    {
        var previous = updates.Select(update => (update.State, update.State.Current, update.State.IsTracked, update.State.UpdatedUtc)).ToArray();
        var applied = completions.Select(record => record.Applied).ToArray();
        try
        {
            foreach (var (state, count, inventoryBacked) in updates)
            {
                if (count < 0 || state.Target < 0) throw new ArgumentOutOfRangeException(nameof(updates));
                if (!inventoryBacked) state.Current = (int)Math.Clamp((long)state.Current + count, 0, state.Target);
                if (trackCampaign) state.IsTracked = true;
                state.UpdatedUtc = now;
            }
            foreach (var record in completions) record.Applied = true;
            persist();
        }
        catch
        {
            foreach (var (state, current, tracked, updated) in previous)
            { state.Current = current; state.IsTracked = tracked; state.UpdatedUtc = updated; }
            for (var index = 0; index < completions.Count; index++) completions[index].Applied = applied[index];
            throw;
        }
    }
}
