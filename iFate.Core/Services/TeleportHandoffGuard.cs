using System.Numerics;

namespace iFate.Services;

public enum TeleportHandoffResult { None, Waiting, Arrived, Failed, CharacterChanged }

/// <summary>Tracks an accepted request until observed arrival, rather than treating dispatch as travel.</summary>
public sealed class TeleportHandoffGuard
{
    public AetheryteRouteHint? Destination { get; private set; }
    private ulong character;
    private uint sourceTerritory;
    private Vector3 sourcePosition;
    private DateTime requestedUtc;
    private bool observedActivity;
    public bool IsPending => this.Destination is not null;

    public void Begin(AetheryteRouteHint destination, ulong characterId, uint territory, Vector3 position, DateTime now)
    {
        if (this.IsPending) throw new InvalidOperationException("A teleport handoff is already pending.");
        this.Destination = destination;
        this.character = characterId;
        this.sourceTerritory = territory;
        this.sourcePosition = position;
        this.requestedUtc = now;
        this.observedActivity = false;
    }

    public TeleportHandoffResult Observe(ulong characterId, bool hasPlayer, uint territory, Vector3 position,
        bool casting, bool loading, DateTime now, float completionDistance)
    {
        if (this.Destination is not { } destination) return TeleportHandoffResult.None;
        // A temporarily absent player during loading is not a character change.
        if (characterId != 0 && characterId != this.character) return this.Finish(TeleportHandoffResult.CharacterChanged);
        var elapsed = now - this.requestedUtc;
        this.observedActivity |= casting || loading;
        if (elapsed >= TimeSpan.FromMinutes(2)) return this.Finish(TeleportHandoffResult.Failed);
        if (loading || casting || !hasPlayer) return TeleportHandoffResult.Waiting;
        var near = territory == destination.TerritoryTypeRowId
            && Vector2.Distance(new(position.X, position.Z), destination.WorldPosition) <= completionDistance;
        if (near && (territory != this.sourceTerritory
            || Vector3.Distance(position, this.sourcePosition) >= completionDistance
            || this.observedActivity && elapsed >= TimeSpan.FromMilliseconds(500)))
            return this.Finish(TeleportHandoffResult.Arrived);
        if (elapsed >= TimeSpan.FromSeconds(30)) return this.Finish(TeleportHandoffResult.Failed);
        return TeleportHandoffResult.Waiting;
    }

    public void Clear() => this.Destination = null;
    private TeleportHandoffResult Finish(TeleportHandoffResult result) { this.Clear(); return result; }
}
