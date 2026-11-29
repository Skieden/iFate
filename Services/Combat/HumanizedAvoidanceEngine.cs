using System.Numerics;

namespace iFate.Services.Combat;

/// <summary>
/// Optional movement variation model. Final destinations still require hazard validation.
/// </summary>
public sealed class HumanizedAvoidanceEngine
{
    // Reaction time distributions (milliseconds)
    // Tunable simulation parameters, not measured player behaviour.
    private static readonly (float Min, float Max, float Weight)[] ReactionTimeDistribution =
    [
        (120f, 180f, 0.15f), // elite gamer reflex (15%)
        (180f, 250f, 0.50f), // average (50%)
        (250f, 350f, 0.25f), // slightly slow (25%)
        (350f, 500f, 0.08f), // distracted (8%)
        (500f, 1200f, 0.02f), // tunnel vision/panic (2%)
    ];

    // Perceptual uncertainty: humans misread hazard zones
    // ±0.3-0.8m uncertainty on hazard boundaries
    private static readonly (float Min, float Max, float Weight)[] PositionUncertaintyDistribution =
    [
        (-0.12f, 0.12f, 0.20f), // very precise read (20%)
        (-0.30f, 0.30f, 0.50f), // normal read (50%)
        (-0.55f, 0.55f, 0.25f), // slightly off (25%)
        (-0.80f, 1.20f, 0.05f), // misread/wrong (5%)
    ];

    // Movement imperfection — humans don't move in straight lines
    // and sometimes overshoot/undershoot their destination
    private static readonly (float Min, float Max, float Weight)[] OvershotDistribution =
    [
        (-0.25f, 0.25f, 0.60f), // almost perfect (60%)
        (0.25f, 0.80f, 0.25f), // slight overshoot (25%)
        (-0.80f, -0.25f, 0.10f), // undershoot (10%)
        (0.80f, 1.50f, 0.05f), // big overshoot (5%)
    ];

    // Job-based profiles that affect behavior
    private readonly Dictionary<uint, PlayerBehaviorProfile> jobProfiles =
        new()
        {
            // Tanks — Brave, slight greed, moderate tunnel vision in DRK stance
            [19] = new("GLA/PLD", Bravery: 0.85f, Greed: 0.15f, TunnelVision: 0.12f, PanicRecoveryMs: 800),
            [21] = new("MRD/WAR", Bravery: 0.90f, Greed: 0.20f, TunnelVision: 0.15f, PanicRecoveryMs: 700),
            [32] = new("DRK", Bravery: 0.75f, Greed: 0.25f, TunnelVision: 0.25f, PanicRecoveryMs: 650),
            [37] = new("GNB", Bravery: 0.88f, Greed: 0.18f, TunnelVision: 0.10f, PanicRecoveryMs: 750),

            // Healers — Conservative, highest tunnel vision while casting, panic-prone
            [24] = new("CNJ/WHM", Bravery: 0.40f, Greed: 0.05f, TunnelVision: 0.35f, PanicRecoveryMs: 1200),
            [28] = new("SCH", Bravery: 0.55f, Greed: 0.10f, TunnelVision: 0.28f, PanicRecoveryMs: 1000),
            [33] = new("AST", Bravery: 0.50f, Greed: 0.08f, TunnelVision: 0.30f, PanicRecoveryMs: 1100),
            [40] = new("SGE", Bravery: 0.60f, Greed: 0.12f, TunnelVision: 0.22f, PanicRecoveryMs: 950),

            // Melee DPS — Moderate bravery, greed on positionals
            [20] = new("PGL/MNK", Bravery: 0.75f, Greed: 0.30f, TunnelVision: 0.08f, PanicRecoveryMs: 700),
            [30] = new("NIN", Bravery: 0.70f, Greed: 0.35f, TunnelVision: 0.10f, PanicRecoveryMs: 750),
            [34] = new("SAM", Bravery: 0.80f, Greed: 0.28f, TunnelVision: 0.06f, PanicRecoveryMs: 650),
            [22] = new("DRG", Bravery: 0.72f, Greed: 0.32f, TunnelVision: 0.08f, PanicRecoveryMs: 700),
            [39] = new("RPR", Bravery: 0.78f, Greed: 0.25f, TunnelVision: 0.09f, PanicRecoveryMs: 680),
            [41] = new("VPR", Bravery: 0.76f, Greed: 0.27f, TunnelVision: 0.07f, PanicRecoveryMs: 690),

            // Ranged DPS — High greed, but mobile
            [23] = new("ARC/BRD", Bravery: 0.65f, Greed: 0.20f, TunnelVision: 0.12f, PanicRecoveryMs: 850),
            [31] = new("MCH", Bravery: 0.70f, Greed: 0.22f, TunnelVision: 0.10f, PanicRecoveryMs: 800),
            [38] = new("DNC", Bravery: 0.68f, Greed: 0.18f, TunnelVision: 0.11f, PanicRecoveryMs: 820),

            // Casters — Highest tunnel vision while casting, stationary greed
            [25] = new("THM/BLM", Bravery: 0.30f, Greed: 0.40f, TunnelVision: 0.45f, PanicRecoveryMs: 1400),
            [27] = new("SMN", Bravery: 0.55f, Greed: 0.15f, TunnelVision: 0.15f, PanicRecoveryMs: 900),
            [35] = new("RDM", Bravery: 0.65f, Greed: 0.20f, TunnelVision: 0.12f, PanicRecoveryMs: 850),
            [42] = new("PCT", Bravery: 0.50f, Greed: 0.18f, TunnelVision: 0.18f, PanicRecoveryMs: 950),
        };

    // Session state
    private float panicLevel;
    private float stressLevel;
    private DateTime lastNearDeathUtc = DateTime.MinValue;
    private DateTime lastAvoidanceDecisionUtc = DateTime.MinValue;
    private float sampledReactionDelayMs;
    private readonly Queue<float> recentDangerValues = new(capacity: 10);
    private readonly Random rng = new();
    private float accumulatedGreedDebt;
    private int consecutiveSafeTicks;
    private bool isInTunnelVisionEpisode;
    private DateTime tunnelVisionEndUtc = DateTime.MinValue;

    // Configuration
    public bool EnableVariableReactionTime { get; set; } = true;
    public bool EnablePositionUncertainty { get; set; } = true;
    public bool EnableMovementImperfection { get; set; } = true;
    public bool EnableGreedMechanic { get; set; } = true;
    public bool EnablePanicMechanic { get; set; } = true;
    public bool EnableCooldownVariance { get; set; } = true;
    public AggressivenessLevel OverrideAggressiveness { get; set; } = AggressivenessLevel.Default;

    public enum AggressivenessLevel
    {
        Default,
        VeryConservative,
        Conservative,
        Balanced,
        Aggressive,
        VeryAggressive
    }

    public HumanizedAvoidanceEngine()
    {
        this.InitializeBiases();
    }

    /// <summary>
    /// Called each combat tick to make a humanized avoidance decision.
    /// Returns null if no move is made, or the target position to move to.
    /// </summary>
    public Vector3? MakeAvoidanceDecision(
        uint jobId,
        float currentHpRatio,
        bool isCasting,
        float gcdProgress, // 0.0-1.0, how far into the current GCD
        float castProgress, // 0.0-1.0, how far into current cast
        Vector3 playerPosition,
        Vector3 playerVelocity,
        Vector3 focusTargetPosition,
        IReadOnlyList<HazardSnapshot> hazards,
        Vector3? currentMoveDestination,
        float currentDanger,
        out AvoidanceDecisionLog? log)
    {
        log = null;
        var profile = this.GetJobProfile(jobId);
        var now = DateTime.UtcNow;

        // Step 1: Update stress/panic state
        this.UpdateStressState(currentHpRatio, currentDanger, profile);

        // Step 2: Check for tunnel vision
        this.UpdateTunnelVision(isCasting, castProgress, profile);

        // Step 3: Variable reaction time — decide if we "notice" each hazard
        var perceivedHazards = this.FilterPerceivedHazards(hazards, profile, now);

        // No perceived hazards = no movement, just like a human who didn't see it
        if (perceivedHazards.Count == 0)
        {
            this.consecutiveSafeTicks++;
            return null;
        }

        // Step 4: Apply greed mechanic — chance to ignore "safe to greed" hits
        if (this.EnableGreedMechanic)
        {
            perceivedHazards = this.ApplyGreedFilter(perceivedHazards, currentHpRatio, gcdProgress, profile, playerPosition);
            if (perceivedHazards.Count == 0)
            {
                this.consecutiveSafeTicks++;
                return null;
            }
        }

        // Step 5: Calculate actual danger with human uncertainty
        var effectiveHazards = this.EnablePositionUncertainty
            ? this.ApplyPositionUncertainty(perceivedHazards)
            : perceivedHazards;

        var effectiveDanger = this.ComputeDangerAt(playerPosition, effectiveHazards);

        // Step 6: Check if current position is actually dangerous
        var dangerTolerance = this.CalculateDangerTolerance(profile, currentHpRatio);
        if (effectiveDanger < dangerTolerance && !this.IsInHighRiskZone(playerPosition, effectiveHazards))
        {
            this.consecutiveSafeTicks++;
            return null;
        }

        // Step 7: Variable cooldown — prevent jitter but with natural variance
        var timeSinceLastMove = (now - this.lastAvoidanceDecisionUtc).TotalSeconds;
        var dynamicCooldown = this.EnableCooldownVariance
            ? this.CalculateDynamicCooldown(profile, effectiveDanger)
            : 0.5d;

        if (timeSinceLastMove < dynamicCooldown)
        {
            return null;
        }

        // Step 8: Generate candidate safe positions
        var candidates = this.GenerateHumanizedCandidates(
            playerPosition,
            focusTargetPosition,
            effectiveHazards,
            profile,
            isMelee: jobId is 1 or 2 or 3 or 4 or 19 or 20 or 21 or 22 or 29 or 30 or 32 or 34 or 37 or 39 or 41);

        if (candidates.Count == 0)
        {
            return null;
        }

        // Step 9: Add movement imperfection to all candidates
        if (this.EnableMovementImperfection)
        {
            candidates = this.ApplyMovementImperfection(candidates, playerPosition, focusTargetPosition, hazards);
        }

        // Step 10: Score candidates naturally (not perfectly)
        var bestCandidate = this.SelectCandidateWithHumanBias(candidates, playerPosition, focusTargetPosition, effectiveHazards, profile);

        if (bestCandidate is null)
        {
            return null;
        }

        // Step 11: Panic override
        if (this.EnablePanicMechanic && this.panicLevel > 0.7f)
        {
            bestCandidate = this.ApplyPanicOverride(bestCandidate.Value, playerPosition, profile);
        }

        // Step 12: Overshoot/undershoot
        var finalPosition = this.EnableMovementImperfection
            ? this.ApplyOvershoot(bestCandidate.Value.Position, playerPosition, profile)
            : bestCandidate.Value.Position;

        // Human variation must never turn a safe candidate into a hazardous destination.
        if (!float.IsFinite(finalPosition.X) || !float.IsFinite(finalPosition.Y) || !float.IsFinite(finalPosition.Z)
            || this.ComputeDangerAt(finalPosition, hazards) >= MathF.Min(currentDanger, 60f * profile.Bravery)) return null;

        // Final validity check
        if (Vector3.DistanceSquared(finalPosition, playerPosition) < 0.5f) // Less than ~0.7m
        {
            return null; // Too small a movement, skip it
        }

        this.lastAvoidanceDecisionUtc = now;
        this.consecutiveSafeTicks = 0;
        this.recentDangerValues.Enqueue(effectiveDanger);
        while (this.recentDangerValues.Count > 10)
        {
            _ = this.recentDangerValues.Dequeue();
        }

        log = new AvoidanceDecisionLog(
            DecisionTimeUtc: now,
            ReactionDelayMs: this.sampledReactionDelayMs,
            OriginalDanger: currentDanger,
            PerceivedDanger: effectiveDanger,
            PanicLevel: this.panicLevel,
            StressLevel: this.stressLevel,
            TunnelVision: this.isInTunnelVisionEpisode,
            HpRatio: currentHpRatio,
            HazardsPerceived: perceivedHazards.Count,
            GreedApplied: this.EnableGreedMechanic,
            WasPanicMove: this.panicLevel > 0.7f
        );

        return finalPosition;
    }

    public void ReportNearDeathExperience()
    {
        this.panicLevel = Math.Min(1.0f, this.panicLevel + 0.35f);
        this.lastNearDeathUtc = DateTime.UtcNow;
        this.stressLevel = Math.Min(1.0f, this.stressLevel + 0.25f);
        this.consecutiveSafeTicks = 0;
    }

    public void ReportGreedSuccess()
    {
        this.accumulatedGreedDebt += 0.1f; // Increased greed — got away with it
    }

    public void ReportGreedFailure()
    {
        this.accumulatedGreedDebt = Math.Max(0, this.accumulatedGreedDebt - 0.3f); // Got punished
        this.ReportNearDeathExperience();
    }

    private void UpdateStressState(float hpRatio, float currentDanger, PlayerBehaviorProfile profile)
    {
        // Panic recovery over time
        var timeSinceNearDeath = (float)(DateTime.UtcNow - this.lastNearDeathUtc).TotalSeconds;
        this.panicLevel = Math.Max(0, this.panicLevel - (timeSinceNearDeath / (profile.PanicRecoveryMs / 1000f)));

        // Stress increases with danger, decreases when safe
        var targetStress = currentDanger / 200f; // Normalize to 0-1
        if (hpRatio < 0.3f) targetStress += 0.3f;
        if (hpRatio < 0.15f) targetStress += 0.4f;

        this.stressLevel = this.stressLevel * 0.95f + targetStress * 0.05f; // Slow adjustment

        // Tunnel vision ends
        if (this.isInTunnelVisionEpisode && DateTime.UtcNow > this.tunnelVisionEndUtc)
        {
            this.isInTunnelVisionEpisode = false;
        }
    }

    private void UpdateTunnelVision(bool isCasting, float castProgress, PlayerBehaviorProfile profile)
    {
        if (isCasting && castProgress > 0.3f && castProgress < 0.9f)
        {
            // Chance to go into tunnel vision while casting
            if (!this.isInTunnelVisionEpisode && this.rng.NextDouble() < profile.TunnelVision * 0.35f)
            {
                this.isInTunnelVisionEpisode = true;
                var durationSeconds = this.SampleFromDistribution(
                    [(0.3f, 0.8f, 0.3f), (0.8f, 1.8f, 0.5f), (1.8f, 3.5f, 0.2f)]);
                this.tunnelVisionEndUtc = DateTime.UtcNow.AddSeconds(durationSeconds);
            }
        }
    }

    private IReadOnlyList<HazardSnapshot> FilterPerceivedHazards(
        IReadOnlyList<HazardSnapshot> actualHazards,
        PlayerBehaviorProfile profile,
        DateTime now)
    {
        List<HazardSnapshot> perceived = [];
        this.sampledReactionDelayMs = 0;
        foreach (var hazard in actualHazards)
        {
            // Tunnel vision: might completely miss hazards
            if (this.isInTunnelVisionEpisode && this.rng.NextDouble() < profile.TunnelVision * 0.5f)
            {
                continue; // Didn't perceive this hazard
            }

            // Variable reaction time to noticing
            var reactionMs = this.EnableVariableReactionTime
                ? this.SampleReactionTime(profile)
                : 200f;

            var timeAvailable = hazard.TimeRemaining * 1000f;
            if (timeAvailable < reactionMs)
            {
                continue; // Noticed too late — human can't react in time
            }

            // Stress affects noticing
            if (this.stressLevel > 0.7f && this.rng.NextDouble() < 0.2f)
            {
                continue; // Too stressed to notice clearly
            }

            perceived.Add(hazard);
            this.sampledReactionDelayMs = MathF.Max(this.sampledReactionDelayMs, reactionMs);
        }

        return perceived;
    }

    private IReadOnlyList<HazardSnapshot> ApplyGreedFilter(
        IReadOnlyList<HazardSnapshot> hazards,
        float hpRatio,
        float gcdProgress,
        PlayerBehaviorProfile profile,
        Vector3 playerPosition)
    {
        List<HazardSnapshot> afterGreed = [];
        foreach (var hazard in hazards)
        {
            var isGreedeable = this.IsGreedeable(hazard, playerPosition, hpRatio, gcdProgress, profile);
            if (isGreedeable && this.rng.NextDouble() < this.CalculateGreedChance(profile, hpRatio, gcdProgress))
            {
                continue; // Greeding — ignore this hazard
            }

            afterGreed.Add(hazard);
        }

        return afterGreed;
    }

    private bool IsGreedeable(HazardSnapshot hazard, Vector3 playerPosition, float hpRatio, float gcdProgress, PlayerBehaviorProfile profile)
    {
        if (this.accumulatedGreedDebt > 1.5f)
        {
            return false; // Already greed'd too much
        }

        // Small hazard with room to spare
        var distance = Vector3.Distance(playerPosition, hazard.Origin);
        var radius = hazard.Radius + 1.5f; // Safety buffer
        var overlap = Math.Max(0, radius - distance);

        if (overlap > 2.0f) return false; // Too big to greed
        if (hpRatio < 0.5f) return false; // Too risky at low HP
        if (!hazard.IsTargetingPlayer && overlap < 0.5f) return true; // Barely touching, not targetted — very greedable
        if (hazard.IsTargetingPlayer && overlap < 0.3f && hpRatio > 0.7f) return true; // Small overlap targeting you at high HP

        return false;
    }

    private float CalculateGreedChance(PlayerBehaviorProfile profile, float hpRatio, float gcdProgress)
    {
        var baseGreed = profile.Greed;

        // Greed increases near GCD completion (clipping prevention)
        if (gcdProgress > 0.7f) baseGreed += 0.15f;
        if (gcdProgress > 0.9f) baseGreed += 0.20f;

        // Greed decreases at low HP
        if (hpRatio < 0.5f) baseGreed *= 0.4f;
        if (hpRatio < 0.3f) baseGreed *= 0.15f;

        // Greed decreases with accumulated debt
        baseGreed *= Math.Max(0.1f, 1.0f - this.accumulatedGreedDebt * 0.3f);

        // Greed decreases with consecutive safe ticks (lulled into false security)
        if (this.consecutiveSafeTicks > 20)
        {
            baseGreed *= 1.15f; // Overconfident
        }

        return Math.Clamp(baseGreed, 0, 0.85f);
    }

    private IReadOnlyList<HazardSnapshot> ApplyPositionUncertainty(IReadOnlyList<HazardSnapshot> hazards)
    {
        List<HazardSnapshot> uncertain = [];
        foreach (var hazard in hazards)
        {
            var radiusOffset = this.SampleFromDistribution(PositionUncertaintyDistribution);
            var lengthOffset = this.SampleFromDistribution(PositionUncertaintyDistribution);
            uncertain.Add(hazard with
            {
                Radius = Math.Max(0.5f, hazard.Radius + radiusOffset),
                Length = hazard.Length.HasValue ? Math.Max(0.5f, hazard.Length.Value + lengthOffset) : hazard.Length,
            });
        }

        return uncertain;
    }

    private IReadOnlyList<AvoidanceCandidate> GenerateHumanizedCandidates(
        Vector3 playerPosition,
        Vector3 focusTargetPosition,
        IReadOnlyList<HazardSnapshot> hazards,
        PlayerBehaviorProfile profile,
        bool isMelee)
    {
        // Generate fewer candidates than a computer would
        var count = isMelee ? this.rng.Next(6, 11) : this.rng.Next(8, 14);
        List<AvoidanceCandidate> candidates = [];

        // Base directions considering focus target
        var toTarget = focusTargetPosition - playerPosition;
        var toTarget2D = new Vector2(toTarget.X, toTarget.Z);
        var baseAngle = toTarget2D.LengthSquared() > 0.01f
            ? MathF.Atan2(toTarget2D.Y, toTarget2D.X)
            : this.rng.NextSingle() * MathF.PI * 2;

        // Melee/ranged ranges
        var minRadius = isMelee ? 1.5f : 5f;
        var maxRadius = isMelee ? 4.5f : 12f;

        // Panic — bigger movements
        if (this.panicLevel > 0.5f)
        {
            maxRadius *= 1.3f + (this.panicLevel * 0.5f);
        }

        for (var i = 0; i < count; i++)
        {
            var angleOffset = (i - count / 2) * (MathF.PI / count) * 1.5f;

            // Add some randomness to angle
            angleOffset += (this.rng.NextSingle() - 0.5f) * 0.2f;

            var angle = baseAngle + angleOffset;
            var radius = minRadius + (this.rng.NextSingle() * (maxRadius - minRadius));

            // Bravery affects distance preference
            radius *= profile.Bravery * 0.8f + 0.6f;

            var pos = new Vector3(
                playerPosition.X + MathF.Cos(angle) * radius,
                playerPosition.Y,
                playerPosition.Z + MathF.Sin(angle) * radius);

            var danger = this.ComputeDangerAt(pos, hazards);
            var distToTarget = Vector3.Distance(pos, focusTargetPosition);
            var distToCurrent = Vector3.Distance(pos, playerPosition);

            // Viable if danger is below threshold (with bravery adjustment)
            var threshold = 60f * profile.Bravery;
            var isViable = danger < threshold;

            // Score: prefer positions closer to target but far enough to be safe
            var safetyScore = isViable ? 1000 - danger * 10 : -1000 - danger * 5;
            var rangeScore = -MathF.Abs(distToTarget - (isMelee ? 3f : 10f)) * 20;
            var movementPenalty = distToCurrent * 3f; // Prefer shorter movements

            candidates.Add(new AvoidanceCandidate(
                pos,
                danger,
                distToTarget,
                distToCurrent,
                0f, // Bounds penalty computed later
                safetyScore + rangeScore + movementPenalty));
        }

        return candidates.OrderByDescending(c => c.TotalScore).ToList();
    }

    private IReadOnlyList<AvoidanceCandidate> ApplyMovementImperfection(
        IReadOnlyList<AvoidanceCandidate> candidates,
        Vector3 playerPosition,
        Vector3 focusTargetPosition,
        IReadOnlyList<HazardSnapshot> hazards)
    {
        // Humans slightly overcorrect or undercorrect
        List<AvoidanceCandidate> result = [];
        foreach (var c in candidates)
        {
            var imperfection = new Vector3(
                (this.rng.NextSingle() - 0.5f) * 0.4f,
                0f,
                (this.rng.NextSingle() - 0.5f) * 0.4f);

            var position = c.Position + imperfection;
            var danger = this.ComputeDangerAt(position, hazards);
            result.Add(c with
            {
                Position = position,
                DangerScore = danger,
                DistanceToTarget = Vector3.Distance(position, focusTargetPosition),
                DistanceToCurrent = Vector3.Distance(position, playerPosition),
                TotalScore = c.TotalScore - (danger - c.DangerScore) * 10f,
            });
        }

        return result;
    }

    private AvoidanceCandidate? SelectCandidateWithHumanBias(
        IReadOnlyList<AvoidanceCandidate> candidates,
        Vector3 playerPosition,
        Vector3 focusTargetPosition,
        IReadOnlyList<HazardSnapshot> hazards,
        PlayerBehaviorProfile profile)
    {
        var viable = candidates.Where(c => c.IsViable).ToArray();
        if (viable.Length == 0) return null;

        // Humans don't always pick the absolute best — they pick "good enough"
        // 60% of the time, pick top; 25% pick second; 10% pick third; 5% pick lower
        var pickWeights = viable.Length switch
        {
            1 => new[] { 1.0f },
            2 => new[] { 0.65f, 0.35f },
            3 => new[] { 0.55f, 0.30f, 0.15f },
            4 => new[] { 0.50f, 0.25f, 0.15f, 0.10f },
            _ => new[] { 0.45f, 0.22f, 0.14f, 0.10f, 0.06f, 0.03f },
        };

        var cumulative = 0f;
        var roll = this.rng.NextSingle();
        for (var i = 0; i < Math.Min(viable.Length, pickWeights.Length); i++)
        {
            cumulative += pickWeights[i];
            if (roll < cumulative)
            {
                return viable[i];
            }
        }

        return viable[0];
    }

    private AvoidanceCandidate ApplyPanicOverride(AvoidanceCandidate candidate, Vector3 playerPosition, PlayerBehaviorProfile profile)
    {
        // Panic moves are bigger and can sometimes go the wrong way
        var randomAngle = this.rng.NextSingle() * MathF.PI * 2;
        var panicDistance = 2.0f + (this.panicLevel * 4.0f);

        return candidate with
        {
            Position = new Vector3(
                playerPosition.X + MathF.Cos(randomAngle) * panicDistance,
                playerPosition.Y,
                playerPosition.Z + MathF.Sin(randomAngle) * panicDistance),
        };
    }

    private Vector3 ApplyOvershoot(Vector3 targetPosition, Vector3 playerPosition, PlayerBehaviorProfile profile)
    {
        var direction = targetPosition - playerPosition;
        var distance = direction.Length();
        if (distance < 0.1f) return targetPosition;

        direction = Vector3.Normalize(direction);
        var overshootAmount = this.SampleFromDistribution(OvershotDistribution);

        // Panic increases overshoot
        overshootAmount += this.panicLevel * 0.5f;

        return targetPosition + (direction * overshootAmount);
    }

    private float CalculateDynamicCooldown(PlayerBehaviorProfile profile, float effectiveDanger)
    {
        var baseCooldown = 0.5d; // Slightly shorter than rigid 1.5s
        var variance = this.rng.NextDouble() * 0.5d; // 0-0.5s random extra

        // Danger increases urgency / lowers cooldown
        if (effectiveDanger > 80f) variance *= 0.3d;
        if (effectiveDanger > 150f) variance *= 0.1d;

        // Stress increases indecision = longer cooldown-variance (but shorter absolute)
        if (this.stressLevel > 0.6f)
        {
            baseCooldown *= 0.85d; // Faster decisions when stressed
            variance *= 1.3d; // But more variable
        }

        // Panic — fastest cooldown but with more jitter
        if (this.panicLevel > 0.5f)
        {
            baseCooldown *= 0.6d;
            variance *= 0.5d; // Less variance when panicking
        }

        return (float)(baseCooldown + variance);
    }

    private float CalculateDangerTolerance(PlayerBehaviorProfile profile, float hpRatio)
    {
        var baseTolerance = 50f;
        if (hpRatio < 0.5f) baseTolerance *= 0.7f;
        if (hpRatio < 0.25f) baseTolerance *= 0.5f;
        baseTolerance *= profile.Bravery;
        return baseTolerance;
    }

    private bool IsInHighRiskZone(Vector3 position, IReadOnlyList<HazardSnapshot> hazards)
    {
        return hazards.Any(h => Vector3.Distance(position, h.Origin) < h.Radius * 0.5f);
    }

    private float ComputeDangerAt(Vector3 position, IReadOnlyList<HazardSnapshot> hazards)
    {
        var totalDanger = 0f;
        foreach (var hazard in hazards)
        {
            if (hazard.IsExpired)
                continue;

            var distance = this.CalculateDistanceToHazard(position, hazard);
            var danger = this.CalculateDangerAtDistance(distance, hazard);
            totalDanger += danger;
        }

        return totalDanger;
    }

    private float CalculateDistanceToHazard(Vector3 position, HazardSnapshot hazard)
    {
        return hazard.Shape switch
        {
            HazardShape.Circle => Vector3.Distance(position, hazard.Origin) - hazard.Radius,
            HazardShape.Donut => Math.Abs(Vector3.Distance(position, hazard.Origin) - hazard.Radius),
            _ => Vector3.Distance(position, hazard.Origin),
        };
    }

    private float CalculateDangerAtDistance(float distance, HazardSnapshot hazard)
    {
        if (distance <= 0)
            return hazard.EffectiveDanger;

        var falloff = MathF.Exp(-distance / hazard.Radius);
        return hazard.EffectiveDanger * falloff;
    }

    private float SampleReactionTime(PlayerBehaviorProfile profile)
    {
        List<(float Min, float Max, float Weight)> distribution = [];
        foreach (var (min, max, weight) in ReactionTimeDistribution)
        {
            // Bravery and stress affect reaction time
            var adjustedMin = min;
            var adjustedMax = max;

            // High bravery = slightly faster reactions
            adjustedMin *= 0.9f + (1.0f - profile.Bravery) * 0.2f;
            adjustedMax *= 0.9f + (1.0f - profile.Bravery) * 0.2f;

            // Tunnel vision = MUCH slower (missing the visual cue)
            if (this.isInTunnelVisionEpisode)
            {
                adjustedMin *= 2.0f;
                adjustedMax *= 2.5f;
            }

            // Stress also slows reactions
            if (this.stressLevel > 0.5f)
            {
                adjustedMin *= 1.0f + this.stressLevel * 0.3f;
                adjustedMax *= 1.0f + this.stressLevel * 0.4f;
            }

            distribution.Add((Math.Min(adjustedMin, adjustedMax - 1f), adjustedMax, weight));
        }

        return this.SampleFromDistribution(distribution.ToArray());
    }

    private float SampleFromDistribution((float Min, float Max, float Weight)[] distribution)
    {
        var totalWeight = distribution.Sum(d => d.Weight);
        var roll = this.rng.NextDouble() * totalWeight;
        var cumulative = 0f;

        foreach (var (min, max, weight) in distribution)
        {
            cumulative += weight;
            if (roll < cumulative)
            {
                return min + (float)(this.rng.NextDouble() * (max - min));
            }
        }

        var last = distribution[^1];
        return last.Min + (float)(this.rng.NextDouble() * (last.Max - last.Min));
    }

    internal PlayerBehaviorProfile GetJobProfile(uint jobId)
    {
        jobId = jobId switch { 1 => 19, 2 => 20, 3 => 21, 4 => 22, 5 => 23, 6 => 24, 7 => 25, 26 => 27, 29 => 30, _ => jobId };
        if (this.jobProfiles.TryGetValue(jobId, out var profile))
        {
            return profile;
        }

        return new PlayerBehaviorProfile(
            "Unknown",
            Bravery: 0.70f,
            Greed: 0.15f,
            TunnelVision: 0.12f,
            PanicRecoveryMs: 800);
    }

    private void InitializeBiases()
    {
        // Slow-start biases to simulate "settling into the fight"
    }
}

/// <summary>
/// Describes a player's natural defensive tendencies based on job/experience.
/// </summary>
internal sealed record PlayerBehaviorProfile(
    string Name,
    float Bravery, // 0.0-1.0, higher = stays closer to danger by choice
    float Greed, // 0.0-1.0, higher = more likely to eat hits to maintain uptime
    float TunnelVision, // 0.0-1.0, higher = misses hazards during casts/rotations
    int PanicRecoveryMs // Time for panic to decay to baseline (ms)
);

/// <summary>
/// Log of an avoidance decision for debugging and learning.
/// </summary>
public readonly record struct AvoidanceDecisionLog(
    DateTime DecisionTimeUtc,
    float ReactionDelayMs,
    float OriginalDanger,
    float PerceivedDanger,
    float PanicLevel,
    float StressLevel,
    bool TunnelVision,
    float HpRatio,
    int HazardsPerceived,
    bool GreedApplied,
    bool WasPanicMove);
