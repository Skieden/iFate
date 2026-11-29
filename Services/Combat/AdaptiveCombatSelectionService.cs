namespace iFate.Services.Combat;

internal sealed class AdaptiveCombatSelectionService
{
    public IReadOnlyList<AdaptiveCombatCandidate> OrderCandidates(IEnumerable<AdaptiveCombatCandidate> candidates)
        => candidates
            .OrderByDescending(candidate => candidate.Ready)
            .ThenByDescending(candidate => candidate.Score)
            .ToArray();
}
