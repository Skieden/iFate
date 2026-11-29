namespace iFate.Services;

public enum InventoryMaintenanceKind { Onion, Materia }
public sealed class InventoryMaintenanceIntent
{
    public Guid Attempt { get; set; } = Guid.NewGuid();
    public ulong Character { get; set; }
    public uint World { get; set; }
    public uint Job { get; set; }
    public uint Zone { get; set; }
    public InventoryMaintenanceKind Kind { get; set; }
    public DateTime CreatedUtc { get; set; }
    public int Slot { get; set; } = -1;
    public uint ItemId { get; set; }
    public string EquipmentIdentity { get; set; } = "";
    public int Bond { get; set; }
    public byte Rank { get; set; }
    public byte Stars { get; set; }
    public uint CompanionXp { get; set; }
    public uint CompanionEntity { get; set; }
    public Dictionary<string, int> Bags { get; set; } = [];
    public bool Submitted { get; set; }
}

public static class InventoryMaintenancePolicy
{
    public static bool CanFeedOnion(byte rank, byte stars, uint xp, int onions)
        => rank is >= 10 and <= 19 && stars < 10 && rank == 10 + stars && xp == 0 && onions > 0;

    public static bool OnionReceipt(InventoryMaintenanceIntent before, byte rank, byte stars, uint xp,
        IReadOnlyDictionary<string, int> after)
        => before.Submitted && before.Kind == InventoryMaintenanceKind.Onion && before.Rank == rank
            && stars == before.Stars + 1 && xp == before.CompanionXp
            && ExactInventoryDelta(before.Bags, after, "8166:0", -1);

    public static bool MateriaReceipt(InventoryMaintenanceIntent before, string identity, int bond,
        IReadOnlyDictionary<string, int> after, Func<uint, bool> isMateria)
    {
        if (!before.Submitted || before.Kind != InventoryMaintenanceKind.Materia || identity != before.EquipmentIdentity
            || before.Bond != 10000 || bond is < 0 or >= 10000) return false;
        var changed = before.Bags.Keys.Concat(after.Keys).Distinct().Where(k => before.Bags.GetValueOrDefault(k) != after.GetValueOrDefault(k)).ToArray();
        return changed.Length == 1 && uint.TryParse(changed[0].Split(':')[0], out var item)
            && isMateria(item) && ExactInventoryDelta(before.Bags, after, changed[0], 1);
    }

    public static bool ExactInventoryDelta(IReadOnlyDictionary<string, int> before,
        IReadOnlyDictionary<string, int> after, string changedKey, int expected)
        => before.Keys.Concat(after.Keys).Append(changedKey).Distinct().All(key =>
            (long)after.GetValueOrDefault(key) - before.GetValueOrDefault(key) == (key == changedKey ? expected : 0));
}
