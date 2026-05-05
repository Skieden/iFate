using System.Collections.Generic;

namespace iFate.Services;

public static class LeveAutomationHelper
{
    public static int? GetPreferredMappedQuestId(bool preferMapped, IReadOnlyDictionary<string, int?> mapping, string progressKey)
    {
        if (!preferMapped) return null;
        if (mapping is null) return null;
        if (mapping.TryGetValue(progressKey, out var v) && v.HasValue && v.Value > 0) return v;
        return null;
    }
}
