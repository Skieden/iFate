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
    private FateInteractionState? observedRadarInteraction;
    private DateTime observedRadarAfter;
    private IReadOnlyList<IBattleChara> observedRadarTargets = [];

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

    private IReadOnlyList<IBattleChara> GetCombatRadarTargets(FateInteractionState interaction, IFate liveFate, Vector3 playerPosition)
    {
        if (ReferenceEquals(this.observedRadarInteraction, interaction) && DateTime.UtcNow < this.observedRadarAfter)
            return this.observedRadarTargets.Where(t => t.Address != IntPtr.Zero && t.CurrentHp > 0 && t.IsTargetable
                && !this.IsFateInteractionNpc(t, liveFate)).ToArray();
        this.observedRadarInteraction = interaction;
        this.observedRadarAfter = DateTime.UtcNow.AddMilliseconds(250);
        this.RefreshFateBattleTargetProfile(interaction, liveFate);

        return this.observedRadarTargets = this.objectTable
            .OfType<IBattleChara>()
            .Where(candidate => candidate.Address != IntPtr.Zero
                && !this.IsFateInteractionNpc(candidate, liveFate)
                && candidate.IsTargetable
                && candidate.CurrentHp > 0
                && (this.IsSelectedFateForlorn(candidate, liveFate)
                    || (IsBattleNpcObject(candidate) && IsHostileBattleNpcObject(candidate)
                    && !this.IsKnownFriendlyBattleNpc(candidate)
                    && (candidate.TargetObjectId == this.objectTable.LocalPlayer?.GameObjectId
                        || candidate.CastTargetObjectId == this.objectTable.LocalPlayer?.GameObjectId
                        || interaction.Retaliation.Tracks(candidate.GameObjectId)))
                    || this.IsFateBattleNpcObject(candidate, liveFate, interaction)))
            .ToList();
    }

    internal CombatRadarSnapshot BuildCombatRadarSnapshot(FateInteractionState interaction, IFate liveFate, Vector3 playerPosition)
    {
        var targets = this.GetCombatRadarTargets(interaction, liveFate, playerPosition);
        if (targets.Count == 0)
        {
            interaction.EngagedFateMobIds.Clear(); interaction.EngagedFateMobCount = 0; interaction.UnengagedFateMobCount = 0;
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

        var retaliationTarget = interaction.Retaliation.Select(contacts.Select(c => c.Target.GameObjectId).ToArray(),
            contacts.Where(c => c.IsTargetingPlayer).Select(c => c.Target.GameObjectId), this.targetManager.Target?.GameObjectId ?? 0);
        interaction.EngagedFateMobIds.Clear();
        foreach (var contact in contacts.Where(c => c.IsTargetingPlayer)) interaction.EngagedFateMobIds.Add(contact.Target.GameObjectId);
        interaction.EngagedFateMobCount = interaction.EngagedFateMobIds.Count;
        interaction.UnengagedFateMobCount = contacts.Length - interaction.EngagedFateMobCount;
        var player = this.objectTable.LocalPlayer;
        var hp = player is { MaxHp: > 0 } ? (float)player.CurrentHp / player.MaxHp : 1;
        var forlornTarget = CombatPriorityPolicy.ForlornTarget(contacts.Select(c => (c.Target.GameObjectId, c.Target.NameId)).ToArray(),
            this.targetManager.Target?.GameObjectId ?? 0);
        interaction.PriorityForlornId = forlornTarget;
        var gatheringTarget = interaction.Gathering.Observe(contacts.Select(c => new GatheringEnemy(c.Target.GameObjectId,
            c.IsTargetingPlayer || interaction.Retaliation.Tracks(c.Target.GameObjectId), c.DistanceToPlayer,
            this.IsFateBattleNpcObject(c.Target, liveFate, interaction))).ToArray(), forlornTarget == 0 && player?.ClassJob.Value.Role == 1 && !this.HasPendingCollectionTurnIn(interaction)
                && FarmingComparisonPolicies.AllowPull(liveFate.Progress, this.configuration.FarmingRun.PullStopAtProgress),
            FateDisplayMath.IsBossObjectiveIcon(liveFate.GameData.ValueNullable?.Icon ?? 0), hp,
            this.configuration.FarmingRun.PullStopHp / 100f, this.configuration.FarmingRun.PullResumeHp / 100f, DateTime.UtcNow,
            this.configuration.FarmingRun.LimitGatherDistance ? Math.Clamp(this.configuration.FarmingRun.PullReach, 1, 300) : 0,
            this.configuration.FarmingRun.LimitGatherCount ? Math.Clamp(this.configuration.FarmingRun.PullMaximum, 1, 30) : 0);
        var eligibleIds = contacts.Where(c => CombatPriorityPolicy.EligibleDespitePathFailure(c.Target.NameId,
            interaction.Gathering.IsExcluded(c.Target.GameObjectId, DateTime.UtcNow))).Select(c => c.Target.GameObjectId).ToHashSet();
        if (eligibleIds.Count == 0) return new CombatRadarSnapshot(contacts, [], null, null, "All observed targets are temporarily unreachable");
        var clusters = this.BuildCombatRadarClusters(interaction, liveFate, contacts);
        var primaryCluster = clusters
            .OrderByDescending(cluster => cluster.Score)
            .FirstOrDefault();
        var focus = primaryCluster is null
            ? null
            : this.ResolveCombatRadarFocusSelection(interaction, primaryCluster);
        // Preserve the player's valid FATE target across score/cluster changes and
        // backend handoffs. Reacquire only after it leaves the eligible live set.
        var externalAttacker = contacts.Where(c => eligibleIds.Contains(c.Target.GameObjectId) && interaction.Retaliation.Tracks(c.Target.GameObjectId)
            && !this.IsFateBattleNpcObject(c.Target, liveFate, interaction)).Select(c => c.Target.GameObjectId).FirstOrDefault();
        var priorityTarget = CombatPriorityPolicy.HighestEligibleTarget(eligibleIds, forlornTarget, externalAttacker, gatheringTarget, retaliationTarget);
        if (priorityTarget == 0 && this.configuration.FarmingRun.PreferPartyFateTargets)
        {
            foreach (var member in this.partyList)
            {
                var partyTarget = member.GameObject?.TargetObjectId ?? 0;
                if (member.ContentId != this.playerState.ContentId && eligibleIds.Contains(partyTarget))
                { priorityTarget = partyTarget; break; }
            }
        }
        var retainedId = priorityTarget != 0 ? priorityTarget : CombatTargetRetentionPolicy.Select(eligibleIds,
            this.targetManager.Target?.GameObjectId ?? 0, interaction.LockedCombatTargetId,
            eligibleIds.Contains(focus?.Target.GameObjectId ?? 0) ? focus!.Value.Target.GameObjectId : eligibleIds.First());
        var selected = contacts.First(c => c.Target.GameObjectId == retainedId);
        interaction.LockedCombatTargetId = retainedId;
        primaryCluster = clusters.FirstOrDefault(c => c.Contacts.Any(t => t.Target.GameObjectId == retainedId));
        focus = new CombatRadarFocusSelection(selected.Target, 100, primaryCluster?.Contacts.Count ?? 1,
            primaryCluster?.CenterPosition ?? selected.Target.Position, selected.DistanceToPlayer);
        var summary = forlornTarget != 0 ? $"FORLORN PRIORITY: {selected.Target.Name}; gathering suspended"
            : externalAttacker != 0 ? $"Retaliating against outside attacker {selected.Target.Name}; gathering suspended"
            : gatheringTarget != 0 ? $"Gathering FATE pack: {interaction.Gathering.Engaged}/{interaction.Gathering.Total}; pulling {selected.Target.Name}"
            : interaction.Gathering.Phase == TankPullPhase.Burning ? $"Holding pack for job AoE; {interaction.Gathering.Engaged} engaged"
            : retaliationTarget != 0 ? $"Retaliating against {selected.Target.Name} until it dies"
            : this.BuildCombatRadarSummary(interaction, contacts.Length, clusters.Count, focus);
        return new CombatRadarSnapshot(contacts, clusters, primaryCluster, focus, summary);
    }

    private IReadOnlyList<CombatRadarCluster> BuildCombatRadarClusters(FateInteractionState interaction, IFate liveFate, IReadOnlyList<CombatRadarContact> contacts)
    {
        var remainingIndices = new HashSet<int>(Enumerable.Range(0, contacts.Count));
        List<CombatRadarCluster> clusters = [];

        while (remainingIndices.Count > 0)
        {
            var seedIndex = remainingIndices
                .OrderBy(index => contacts[index].DistanceToPlayer)
                .First();
            var queue = new Queue<int>();
            List<int> clusterIndices = [];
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

        // Keep a healthy, reachable target unless a replacement is materially better.
        // Small distance/cluster fluctuations otherwise cause visible target thrashing.
        var incumbent = primaryCluster.Contacts.FirstOrDefault(contact => contact.IsCurrentTarget || contact.IsTrackedTarget);
        if (bestContact is not null
            && incumbent.Target is not null
            && incumbent.Target.Address != bestContact.Value.Target.Address)
        {
            var incumbentScore = this.ScoreCombatRadarContact(interaction, incumbent, primaryCluster.Contacts.Count, primaryCluster.Score);
            if (incumbent.DistanceToPlayer <= 25f && incumbentScore >= bestScore - 22f)
            {
                bestContact = incumbent;
                bestScore = incumbentScore;
            }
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

        if (this.configuration.StandAndFightAfterRoundup) return focus.Target.Position;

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

        if (this.configuration.StandAndFightAfterRoundup)
            return $"Gathering: {interaction.EngagedFateMobCount}/{contactCount} eligible enemies engaged; {interaction.Gathering.Unreachable} unreachable; "
                + (this.ShouldUseTankCombatRoundup(interaction, contactCount) ? "gathering toward " : "holding ") + selectedFocus.Target.Name;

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
        return interaction.Gathering.Target != 0 && !interaction.Gathering.Emergency
            && interaction.LockedCombatTargetId == interaction.Gathering.Target
            && this.objectTable.LocalPlayer?.ClassJob.Value.Role == 1
            && !this.HasPendingCollectionTurnIn(interaction);
    }
    private static bool IsTankJob(uint jobId)
        => jobId is 1u or 19u or 3u or 21u or 32u or 37u;
}

