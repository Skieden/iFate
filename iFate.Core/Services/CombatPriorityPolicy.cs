namespace iFate.Services;

public static class CombatPriorityPolicy
{
    public static ulong HighestEligibleTarget(IReadOnlySet<ulong> eligible, params ulong[] priorities)
        => priorities.FirstOrDefault(id => id != 0 && eligible.Contains(id));
    // Verified against installed BNpcName rows: Forlorn maiden / the Forlorn.
    public static bool IsForlorn(uint nameId) => nameId is 6737 or 6738;
    public static bool IsSelectedFateForlorn(uint nameId, uint objectFateId, uint selectedFateId, bool insideBounds)
        => IsForlorn(nameId) && selectedFateId != 0
            && (objectFateId == selectedFateId || objectFateId == 0 && insideBounds);
    public static bool EligibleDespitePathFailure(uint nameId, bool pathExcluded) => IsForlorn(nameId) || !pathExcluded;
    public static ulong ForlornTarget(IReadOnlyList<(ulong Id, uint NameId)> nearestFirst, ulong current)
    {
        var priority = nearestFirst.Where(t => IsForlorn(t.NameId)).ToArray();
        return priority.Any(t => t.Id == current) ? current : priority.Select(t => t.Id).FirstOrDefault();
    }
}
