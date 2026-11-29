namespace iFate.Services;

// Values are the game's ClassJob.Role values, rather than a fixed list of job IDs.
public enum JobCombatRole : byte { NonCombat, Tank, Melee, Ranged, Healer }
public enum JobCombatPattern { Waiting, Gathering, SingleTarget, Pack, Boss, Emergency, PartyRecovery }

public sealed record JobCombatContext(uint JobId, string JobName, int Level, JobCombatRole Role,
    bool InCombat, bool HasTarget, int EngagedMobs, int NearbyTargets, bool Gathering, bool Boss,
    float SelfHp, float TargetHp, float HpLossPerSecond, bool IncomingSingleCast, bool IncomingAreaCast,
    int LowPartyMembers, bool OptimizeClearSpeed = false, bool PriorityTarget = false, float EstimatedSecondsToDie = float.PositiveInfinity);

public sealed record JobCombatIntent(JobCombatPattern Pattern, string Description, string? SpecialCommand = null,
    int Priority = 0, float Duration = 3, float Cooldown = 8);

public static class JobCombatPlanner
{
    public static JobCombatIntent Plan(JobCombatContext context)
    {
        if (context.JobId == 0 || context.Role == JobCombatRole.NonCombat || context.Level < 1
            || !context.InCombat || !context.HasTarget) return new(JobCombatPattern.Waiting, "Waiting for a combat target");
        var hp = float.IsFinite(context.SelfHp) ? Math.Clamp(context.SelfHp, 0, 1) : 1;
        if (hp <= .28f)
            return context.Role == JobCombatRole.Tank
                ? new(JobCombatPattern.Emergency, "Emergency tank mitigation; preserve the job's emergency rotation", "DefenseSingle", 100, 3, 6)
                : new(JobCombatPattern.Emergency, "Emergency recovery using available job/role healing", "HealSingle", 100, 3, 4);
        if (context.Role == JobCombatRole.Healer && context.LowPartyMembers >= 2)
            return new(JobCombatPattern.PartyRecovery, "Party healing before damage", "HealArea", 90, 3, 5);
        if (context.Role == JobCombatRole.Healer && context.LowPartyMembers == 1)
            return new(JobCombatPattern.PartyRecovery, "Recover the injured party member", "HealSingle", 85, 3, 4);
        if (context.Role == JobCombatRole.Tank
            && (context.IncomingSingleCast || hp < .72f && context.EngagedMobs >= 2 || context.HpLossPerSecond >= .12f))
            return new(context.Gathering ? JobCombatPattern.Gathering : context.Boss ? JobCombatPattern.Boss : JobCombatPattern.Pack,
                "Mitigate incoming damage with available tank cooldowns", "DefenseSingle", 80, 3, 8);
        if (hp < .5f)
            return new(JobCombatPattern.Emergency, "Recovery before further damage", "HealSingle", 75, 3, 5);
        if (context.IncomingAreaCast)
            return new(context.Boss ? JobCombatPattern.Boss : JobCombatPattern.Pack, "Area mitigation while preserving the held target", "DefenseArea", 70, 3, 10);
        if (context.Gathering && !context.PriorityTarget)
            return new(JobCombatPattern.Gathering, "Ranged pull or in-range combo; save burst until the pull settles");
        var pattern = context.Boss ? JobCombatPattern.Boss : context.NearbyTargets >= 3 ? JobCombatPattern.Pack : JobCombatPattern.SingleTarget;
        var description = pattern == JobCombatPattern.Pack
            ? "Job-specific AoE opportunities, combos and resource management"
            : "Job-specific single-target combo, procs and resource management";
        if (context.OptimizeClearSpeed && hp >= .65f)
        {
            var life = context.EstimatedSecondsToDie;
            var dyingSoon = float.IsFinite(life) && life < 4;
            if (context.PriorityTarget && context.TargetHp > .1f && !dyingSoon)
                return new(pattern, "Priority Forlorn: use ready job burst without delaying for ordinary mobs", "Burst", 40, 6, 15);
            if (!context.Boss && context.NearbyTargets < 3 && float.IsFinite(life) && life >= 12 && context.TargetHp > .35f)
                return new(pattern, "Long-lived target: spend ready job burst instead of waiting for a boss", "Burst", 30, 6, 20);
            if (dyingSoon && context.NearbyTargets < 3)
                return new(pattern, description + "; preserve cooldowns for the next target");
        }
        if ((context.Boss || context.NearbyTargets >= 3) && hp >= .75f && context.TargetHp > .35f)
            return new(pattern, description + "; use a burst window when actions are ready", "Burst", 30, 6, 30);
        return new(pattern, description);
    }
}

/// <summary>Protect urgent requests from being overwritten by lower-priority burst windows.</summary>
public sealed class JobCombatRequestGate
{
    private readonly Dictionary<string, DateTime> lastRequests = new(StringComparer.Ordinal);
    private DateTime activeUntil;
    private int activePriority;
    private uint job;
    public void ForJob(uint jobId)
    {
        if (this.job == jobId) return;
        this.job = jobId; this.lastRequests.Clear(); this.activeUntil = DateTime.MinValue; this.activePriority = 0;
    }
    public bool CanRequest(JobCombatIntent intent, DateTime now)
        => intent.SpecialCommand is { } command
            && (now >= this.activeUntil || intent.Priority > this.activePriority)
            && (now < this.activeUntil && intent.Priority > this.activePriority
                || !this.lastRequests.TryGetValue(command, out var last) || now - last >= TimeSpan.FromSeconds(intent.Cooldown));
    public void Accepted(JobCombatIntent intent, DateTime now)
    {
        if (intent.SpecialCommand is null) return;
        this.lastRequests[intent.SpecialCommand] = now; this.activeUntil = now.AddSeconds(intent.Duration); this.activePriority = intent.Priority;
    }
}
