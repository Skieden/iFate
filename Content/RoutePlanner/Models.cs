namespace FateRoutePlanner;

public enum FateKind
{
    Normal,
    Chain,
    Boss
}

[Serializable]
public sealed class ZoneDefinition
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Expansion { get; set; } = string.Empty;
}

[Serializable]
public sealed class FateDefinition
{
    public string Id { get; set; } = string.Empty;
    public string ZoneId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public FateKind Kind { get; set; } = FateKind.Normal;
}

[Serializable]
public sealed class FateProgress
{
    public string FateId { get; set; } = string.Empty;
    public bool Seen { get; set; }
    public bool Done { get; set; }
    public int Count { get; set; }
}
