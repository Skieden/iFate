using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Gui.NamePlate;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const double BattleNpcNamePlateCacheLifetimeSeconds = 60d;

    private readonly Dictionary<ulong, CachedBattleNpcNamePlateKind> battleNpcNamePlateKinds = new();

    private readonly record struct CachedBattleNpcNamePlateKind(NamePlateKind Kind, DateTime SeenUtc);

    private void OnNamePlateDataUpdate(INamePlateUpdateContext context, IReadOnlyList<INamePlateUpdateHandler> handlers)
    {
        var now = DateTime.UtcNow;

        foreach (var handler in handlers)
        {
            if (handler.GameObjectId == 0)
            {
                continue;
            }

            if (handler.NamePlateKind is not (NamePlateKind.BattleNpcEnemy or NamePlateKind.BattleNpcFriendly))
            {
                continue;
            }

            this.battleNpcNamePlateKinds[handler.GameObjectId] = new CachedBattleNpcNamePlateKind(handler.NamePlateKind, now);
        }

        this.PruneBattleNpcNamePlateKinds(now);
    }

    private bool TryGetKnownBattleNpcNamePlateKind(IBattleChara candidate, out NamePlateKind kind)
    {
        kind = default;
        if (candidate.GameObjectId == 0)
        {
            return false;
        }

        if (!this.battleNpcNamePlateKinds.TryGetValue(candidate.GameObjectId, out var cachedKind))
        {
            return false;
        }

        if ((DateTime.UtcNow - cachedKind.SeenUtc).TotalSeconds > BattleNpcNamePlateCacheLifetimeSeconds)
        {
            this.battleNpcNamePlateKinds.Remove(candidate.GameObjectId);
            return false;
        }

        kind = cachedKind.Kind;
        return true;
    }

    private bool IsKnownEnemyBattleNpc(IBattleChara candidate)
        => this.TryGetKnownBattleNpcNamePlateKind(candidate, out var knownKind)
            && knownKind == NamePlateKind.BattleNpcEnemy;

    private bool IsKnownFriendlyBattleNpc(IBattleChara candidate)
    {
        return this.TryGetKnownBattleNpcNamePlateKind(candidate, out var knownKind)
            && knownKind == NamePlateKind.BattleNpcFriendly;
    }

    private void PruneBattleNpcNamePlateKinds(DateTime now)
    {
        if (this.battleNpcNamePlateKinds.Count == 0)
        {
            return;
        }

        var staleKeys = this.battleNpcNamePlateKinds
            .Where(entry => (now - entry.Value.SeenUtc).TotalSeconds > BattleNpcNamePlateCacheLifetimeSeconds)
            .Select(entry => entry.Key)
            .ToArray();
        foreach (var staleKey in staleKeys)
        {
            this.battleNpcNamePlateKinds.Remove(staleKey);
        }
    }
}
