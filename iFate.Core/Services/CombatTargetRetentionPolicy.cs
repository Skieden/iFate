namespace iFate.Services;

public static class CombatTargetRetentionPolicy
{
    public static ulong Select(IReadOnlyCollection<ulong> validTargets, ulong current, ulong locked, ulong preferred)
    {
        if (current != 0 && validTargets.Contains(current)) return current;
        if (locked != 0 && validTargets.Contains(locked)) return locked;
        if (preferred != 0 && validTargets.Contains(preferred)) return preferred;
        return validTargets.FirstOrDefault();
    }
}
