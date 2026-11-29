namespace iFate.Services;

/// <summary>A short health trend for cooldown timing, not a player damage/DPS measurement.</summary>
public sealed class TargetLifeEstimate
{
    private ulong target;
    private uint hp;
    private DateTime observed;
    private float damagePerSecond;
    private float seconds;
    public float Observe(ulong id, uint health, DateTime now)
    {
        var elapsed = (float)(now - this.observed).TotalSeconds;
        if (id == 0 || id != this.target || health > this.hp || elapsed is < 0 or > 4)
        {
            this.target = id; this.hp = health; this.observed = now; this.damagePerSecond = this.seconds = 0;
            return float.PositiveInfinity;
        }
        if (health == 0) return 0;
        if (elapsed < .25f) return this.Estimate(health);
        var rate = (this.hp - health) / elapsed;
        this.damagePerSecond = this.seconds == 0 ? rate : this.damagePerSecond * .65f + rate * .35f;
        this.seconds += elapsed; this.hp = health; this.observed = now;
        return this.Estimate(health);
    }
    private float Estimate(uint health) => this.seconds >= 1 && this.damagePerSecond > 0
        ? health / this.damagePerSecond : float.PositiveInfinity;
}
