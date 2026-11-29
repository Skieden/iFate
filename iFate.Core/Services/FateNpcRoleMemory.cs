namespace iFate.Services;

/// <summary>Retains verified NPC roles across handoffs in one plugin session; bounded and character/zone/FATE scoped.</summary>
public sealed class FateNpcRoleMemory
{
    private readonly HashSet<(ulong Character, uint Zone, uint Fate, ulong Actor)> roles = [];
    private readonly Queue<(ulong Character, uint Zone, uint Fate, ulong Actor)> order = [];
    public void Remember(ulong character, uint zone, uint fate, ulong actor)
    {
        if (character == 0 || fate == 0 || actor == 0) return;
        var key = (character, zone, fate, actor);
        if (!this.roles.Add(key)) return;
        this.order.Enqueue(key);
        if (this.order.Count > 256) this.roles.Remove(this.order.Dequeue());
    }
    public bool Contains(ulong character, uint zone, uint fate, ulong actor) => this.roles.Contains((character, zone, fate, actor));
}
