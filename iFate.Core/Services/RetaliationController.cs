namespace iFate.Services;

public sealed class RetaliationController
{
    private readonly HashSet<ulong> attackers = [];
    public bool Tracks(ulong id) => this.attackers.Contains(id);
    public ulong Select(IReadOnlyCollection<ulong> liveEnemies, IEnumerable<ulong> attackingPlayer, ulong current)
    {
        this.attackers.IntersectWith(liveEnemies);
        this.attackers.UnionWith(attackingPlayer.Where(liveEnemies.Contains));
        return this.attackers.Contains(current) ? current
            : liveEnemies.FirstOrDefault(this.attackers.Contains);
    }
}
