using System.Numerics;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.Types;
using iFate.Services;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private const float CombatRadarClusterRadius = 7.5f;
    private const float CombatRadarAnchorBlendWeight = 0.35f;
    private const float CombatRadarObservableTrustRadius = 36f;
    private const float CombatRadarTankAnchorBlendWeight = 0.6f;

    internal readonly record struct CombatRadarContact(
        IBattleChara Target,
        float DistanceToPlayer,
        float DistanceToFateCenter,
        float HealthRatio,
        bool IsCurrentTarget,
        bool IsTrackedTarget,
        bool IsTargetingPlayer,
        bool IsCasting);

    internal sealed record CombatRadarCluster(
        IReadOnlyList<CombatRadarContact> Contacts,
        Vector3 CenterPosition,
        float AverageDistanceToPlayer,
        float DistanceToFateCenter,
        float Score);

    internal readonly record struct CombatRadarFocusSelection(
        IBattleChara Target,
        float Score,
        int ClusterSize,
        Vector3 ClusterCenterPosition,
        float DistanceToPlayer);

    internal sealed record CombatRadarSnapshot(
        IReadOnlyList<CombatRadarContact> Contacts,
        IReadOnlyList<CombatRadarCluster> Clusters,
        CombatRadarCluster? PrimaryCluster,
        CombatRadarFocusSelection? Focus,
        string Summary);

    private IReadOnlyList<IBattleChara> GetCombatRadarTargets(IFate liveFate, Vector3 playerPosition)
        => this.objectTable
            .OfType<IBattleChara>()
            .Where(candidate => candidate.Address != IntPtr.Zero
                && candidate.IsTargetable
                && candidate.CurrentHp > 0
                // Fast spatial/visibility checks first to avoid expensive interop calls
                && IsWithinLiveFateCombatBounds(candidate.Position, liveFate)
                && this.IsCombatRadarTrackableTarget(candidate, playerPosition)
                // Only ask the client for the object's FateId after cheap filters pass
                && this.IsFateBattleNpcObject(candidate, liveFate))
            .ToList();

    internal CombatRadarSnapshot BuildCombatRadarSnapshot(FateInteractionState interaction, IFate liveFate, Vector3 playerPosition)
    {
        var targets = this.GetCombatRadarTargets(liveFate, playerPosition);
        if (targets.Count == 0)
        {
            return new CombatRadarSnapshot(
                Array.Empty<CombatRadarContact>(),
                Array.Empty<CombatRadarCluster>(),
                null,
                null,
                string.Empty);
        }

        var localPlayerId = this.objectTable.LocalPlayer?.GameObjectId ?? 0;
        var contacts = targets
            .Select(target => new CombatRadarContact(
                target,
                Vector3.Distance(playerPosition, target.Position),
                Vector2.Distance(liveFate.Position.ToVector2(), target.Position.ToVector2()),
                target.MaxHp > 0 ? (float)target.CurrentHp / target.MaxHp : 1f,
                this.targetManager.Target?.Address == target.Address,
                interaction.CombatMobilityTargetAddress == target.Address || interaction.NativeCombatTargetAddress == target.Address,
                localPlayerId != 0 && (target.TargetObjectId == localPlayerId || target.CastTargetObjectId == localPlayerId),
                target.IsCasting))
            .OrderBy(contact => contact.DistanceToPlayer)
            .ToArray();

        var clusters = this.BuildCombatRadarClusters(interaction, liveFate, contacts);
        var primaryCluster = clusters
            .OrderByDescending(cluster => cluster.Score)
            .FirstOrDefault();
        var focus = primaryCluster is null
            ? null
            : this.ResolveCombatRadarFocusSelection(interaction, primaryCluster);
        var summary = this.BuildCombatRadarSummary(interaction, contacts.Length, clusters.Count, focus);
        return new CombatRadarSnapshot(contacts, clusters, primaryCluster, focus, summary);
    }

    private IReadOnlyList<CombatRadarCluster> BuildCombatRadarClusters(FateInteractionState interaction, IFate liveFate, IReadOnlyList<CombatRadarContact> contacts)
    {
        var remainingIndices = new HashSet<int>(Enumerable.Range(0, contacts.Count));
        var clusters = new List<CombatRadarCluster>();

        while (remainingIndices.Count > 0)
        {
            var seedIndex = remainingIndices
                .OrderBy(index => contacts[index].DistanceToPlayer)
                .First();
            var queue = new Queue<int>();
            var clusterIndices = new List<int>();
            queue.Enqueue(seedIndex);
            remainingIndices.Remove(seedIndex);

            while (queue.Count > 0)
            {
                var currentIndex = queue.Dequeue();
                clusterIndices.Add(currentIndex);

                foreach (var candidateIndex in remainingIndices.ToArray())
                {
                    if (Vector2.Distance(
                            ToWorldVector2(contacts[currentIndex].Target.Position),
                            ToWorldVector2(contacts[candidateIndex].Target.Position)) > CombatRadarClusterRadius)
                    {
                        continue;
                    }

                    queue.Enqueue(candidateIndex);
                    remainingIndices.Remove(candidateIndex);
                }
            }

            var clusterContacts = clusterIndices
                .Select(index => contacts[index])
                .ToArray();
            var centerPosition = new Vector3(
                (float)clusterContacts.Average(contact => contact.Target.Position.X),
                (float)clusterContacts.Average(contact => contact.Target.Position.Y),
                (float)clusterContacts.Average(contact => contact.Target.Position.Z));
            var averageDistanceToPlayer = (float)clusterContacts.Average(contact => contact.DistanceToPlayer);
            var distanceToFateCenter = Vector2.Distance(ToWorldVector2(centerPosition), ToWorldVector2(liveFate.Position));
            var score = this.ScoreCombatRadarCluster(interaction, clusterContacts, averageDistanceToPlayer, distanceToFateCenter);
            clusters.Add(new CombatRadarCluster(clusterContacts, centerPosition, averageDistanceToPlayer, distanceToFateCenter, score));
        }

        return clusters
            .OrderByDescending(cluster => cluster.Score)
            .ThenBy(cluster => cluster.AverageDistanceToPlayer)
            .ToArray();
    }

    private float ScoreCombatRadarCluster(FateInteractionState interaction, IReadOnlyList<CombatRadarContact> contacts, float averageDistanceToPlayer, float distanceToFateCenter)
    {
        var score = contacts.Count * 14f;
        score -= averageDistanceToPlayer * 2.35f;
        score -= distanceToFateCenter * 0.22f;
        score += contacts.Any(contact => contact.IsCurrentTarget) ? 24f : 0f;
        score += contacts.Any(contact => contact.IsTrackedTarget) ? 18f : 0f;
        score += contacts.Any(contact => contact.IsTargetingPlayer) ? 20f : 0f;
        score += contacts.Any(contact => contact.IsCasting) ? 8f : 0f;
        score += contacts.Any(contact => contact.HealthRatio < 0.98f) ? 8f : 0f;

        if (interaction.Behavior is FateBehaviorType.BossCombat or FateBehaviorType.DefenseObjective)
        {
            score += MathF.Min(20f, contacts.Max(contact => contact.Target.MaxHp) / 30000f);
        }
        else if (contacts.Count >= this.NativeCombat.ResolveNativeCombatAreaThreshold(interaction))
        {
            score += 6f;
        }

        return score;
    }

    private CombatRadarFocusSelection? ResolveCombatRadarFocusSelection(FateInteractionState interaction, CombatRadarCluster primaryCluster)
    {
        CombatRadarContact? bestContact = null;
        var bestScore = float.NegativeInfinity;
        foreach (var contact in primaryCluster.Contacts)
        {
            var score = this.ScoreCombatRadarContact(interaction, contact, primaryCluster.Contacts.Count, primaryCluster.Score);
            if (score <= bestScore)
            {
                continue;
            }

            bestContact = contact;
            bestScore = score;
        }

        return bestContact is null
            ? null
            : new CombatRadarFocusSelection(
                bestContact.Value.Target,
                bestScore,
                primaryCluster.Contacts.Count,
                primaryCluster.CenterPosition,
                bestContact.Value.DistanceToPlayer);
    }

    internal float ScoreCombatRadarContact(FateInteractionState interaction, CombatRadarContact contact, int clusterSize, float clusterScore)
    {
        var target = contact.Target;
        var localPlayerId = this.objectTable.LocalPlayer?.GameObjectId ?? 0;
        var score = 100f + (clusterScore * 0.18f);
        score -= contact.DistanceToPlayer * 2.6f;
        score -= contact.DistanceToFateCenter * 0.18f;
        score += contact.IsCurrentTarget ? 20f : 0f;
        score += contact.IsTrackedTarget ? 16f : 0f;
        score += contact.HealthRatio < 0.98f ? 12f : 0f;
        score += clusterSize >= this.NativeCombat.ResolveNativeCombatAreaThreshold(interaction) ? 6f : 0f;
        score += contact.IsCasting ? 6f : 0f;
        score += contact.IsTargetingPlayer ? 16f : 0f;
        score += target.IsCasting && localPlayerId != 0 && target.CastTargetObjectId == localPlayerId ? 8f : 0f;

        if (interaction.Behavior is FateBehaviorType.BossCombat or FateBehaviorType.DefenseObjective)
        {
            score += MathF.Min(20f, target.MaxHp / 30000f);
        }
        else
        {
            score += (1f - contact.HealthRatio) * 12f;
        }

        return score;
    }

    private bool IsCombatRadarTrackableTarget(IBattleChara candidate, Vector3 playerPosition)
    {
        if (this.IsKnownFriendlyBattleNpc(candidate))
        {
            return false;
        }

        if (this.IsKnownEnemyBattleNpc(candidate))
        {
            return true;
        }

        var localPlayerId = this.objectTable.LocalPlayer?.GameObjectId ?? 0;
        if (this.targetManager.Target?.Address == candidate.Address
            || localPlayerId != 0 && (candidate.TargetObjectId == localPlayerId || candidate.CastTargetObjectId == localPlayerId))
        {
            return true;
        }

        var distanceToPlayer = Vector3.Distance(playerPosition, candidate.Position);
        if (distanceToPlayer > CombatRadarObservableTrustRadius)
        {
            return false;
        }

        return this.gameGui.WorldToScreen(candidate.Position, out _, out var inView)
            && inView;
    }

    internal CombatRadarCluster? FindCombatRadarCluster(CombatRadarSnapshot radar, IBattleChara target)
        => radar.Clusters.FirstOrDefault(cluster => cluster.Contacts.Any(contact => contact.Target.Address == target.Address));

    internal Vector3 ResolveCombatRadarApproachAnchor(FateInteractionState interaction, CombatRadarSnapshot radar, float desiredRange)
    {
        if (radar.Focus is not { } focus)
        {
            return Vector3.Zero;
        }

        if (radar.PrimaryCluster is not { Contacts.Count: > 1 } primaryCluster)
        {
            return focus.Target.Position;
        }

        if (this.ShouldUseTankCombatRoundup(interaction, primaryCluster.Contacts.Count))
        {
            return this.ResolveCombatRadarTankRoundupAnchor(primaryCluster);
        }

        if (desiredRange <= NativeCombatService.NativeCombatMeleeRange + 1f)
        {
            return focus.Target.Position;
        }

        return Vector3.Lerp(focus.Target.Position, primaryCluster.CenterPosition, CombatRadarAnchorBlendWeight);
    }

    private Vector3 ResolveCombatRadarTankRoundupAnchor(CombatRadarCluster primaryCluster)
    {
        var unclaimedContacts = primaryCluster.Contacts
            .Where(contact => !contact.IsTargetingPlayer && contact.DistanceToPlayer > NativeCombatService.NativeCombatMeleeRange + 1f)
            .ToArray();
        if (unclaimedContacts.Length == 0)
        {
            return primaryCluster.CenterPosition;
        }

        var unclaimedCenter = new Vector3(
            (float)unclaimedContacts.Average(contact => contact.Target.Position.X),
            (float)unclaimedContacts.Average(contact => contact.Target.Position.Y),
            (float)unclaimedContacts.Average(contact => contact.Target.Position.Z));
        return Vector3.Lerp(primaryCluster.CenterPosition, unclaimedCenter, CombatRadarTankAnchorBlendWeight);
    }

    private string BuildCombatRadarSummary(FateInteractionState interaction, int contactCount, int clusterCount, CombatRadarFocusSelection? focus)
    {
        if (focus is not { } selectedFocus)
        {
            return contactCount == 0
                ? string.Empty
                : $"{contactCount} contact(s) on scan.";
        }

        if (this.ShouldUseTankCombatRoundup(interaction, selectedFocus.ClusterSize))
        {
            return $"{contactCount} contact(s) in {clusterCount} pack(s); rounding up a {selectedFocus.ClusterSize}-mob pack around {selectedFocus.Target.Name} at {selectedFocus.DistanceToPlayer:0.#}y";
        }

        return selectedFocus.ClusterSize <= 1
            ? $"{contactCount} contact(s) in {clusterCount} pack(s); driving {selectedFocus.Target.Name} at {selectedFocus.DistanceToPlayer:0.#}y"
            : $"{contactCount} contact(s) in {clusterCount} pack(s); driving a {selectedFocus.ClusterSize}-mob pack around {selectedFocus.Target.Name} at {selectedFocus.DistanceToPlayer:0.#}y";
    }

    internal bool ShouldUseTankCombatRoundup(FateInteractionState interaction, int clusterSize)
    {
        if (clusterSize < 2 || !IsTankJob(this.objectTable.LocalPlayer?.ClassJob.RowId ?? 0))
        {
            return false;
        }

        return interaction.Behavior is FateBehaviorType.GenericCombat or FateBehaviorType.DefenseObjective;
    }

    private static bool IsTankJob(uint jobId)
        => jobId is 1u or 19u or 3u or 21u or 32u or 37u;
}
