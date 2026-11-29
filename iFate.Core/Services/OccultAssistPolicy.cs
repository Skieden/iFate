namespace iFate.Services;
public sealed record OccultBuffDefinition(byte Job, byte Level, uint Action, uint Status);
public sealed record OccultBuffTask(byte Job, uint Action, uint[] Statuses);
public static class OccultAssistPolicy
{
    // Client action/status identifiers. Validate unlock levels and actual status changes at runtime.
    public static readonly OccultBuffDefinition[] Buffs = [new(1, 2, 41589, 4233), new(3, 3, 41597, 4239), new(6, 2, 41609, 4244), new(15, 2, 46603, 4799)];
    public static IReadOnlyList<OccultBuffTask> Plan(IReadOnlyList<byte> levels, IReadOnlyDictionary<uint, float> remaining, int refreshSeconds)
    {
        var threshold = Math.Clamp(refreshSeconds, 30, 600);
        var missing = Buffs.Where(b => b.Job < levels.Count && levels[b.Job] >= b.Level
            && (!remaining.TryGetValue(b.Status, out var seconds) || seconds < threshold)).ToArray();
        if (missing.Length == 0) return [];
        if (levels.Count > 0 && levels[0] >= 15) return [new(0, 46606, missing.Select(b => b.Status).ToArray())];
        return missing.Select(b => new OccultBuffTask(b.Job, b.Action, [b.Status])).ToArray();
    }
    public static bool InSupportedZone(uint zone) => zone is 1252 or 1346;
    public static bool BuffConfirmed(OccultBuffTask task, IReadOnlyDictionary<uint, float> before, IReadOnlyDictionary<uint, float> after)
        => task.Statuses.All(id => after.TryGetValue(id, out var seconds) && seconds > 0
            && (!before.TryGetValue(id, out var previous) || seconds > previous + 2));
}
