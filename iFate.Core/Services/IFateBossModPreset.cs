using System.Text.Json.Nodes;

namespace iFate.Services;

/// <summary>Independently authored iFate defaults using standard BossMod's public preset schema.</summary>
public static class IFateBossModPreset
{
    public const string Name = "iFate FATE combat";
    public const string Movement = "BossMod.Autorotation.MiscAI.NormalMovement";
    public const string FateHelper = "BossMod.Autorotation.MiscAI.FateUtils";
    public const string Viper = "BossMod.Autorotation.ClassVPRUtility";
    public const string AutoTarget = "BossMod.Autorotation.MiscAI.AutoTarget";
    public static string Rotation(uint job) => job switch
    {
        19 or 1 => "PLD", 20 or 2 => "MNK", 21 or 3 => "WAR", 22 or 4 => "DRG", 23 or 5 => "BRD",
        24 or 6 => "WHM", 25 or 7 => "BLM", 27 or 26 => "SMN", 28 => "SCH", 30 or 29 => "NIN",
        31 => "MCH", 32 => "DRK", 33 => "AST", 34 => "SAM", 35 => "RDM", 37 => "GNB", 38 => "DNC",
        39 => "RPR", 40 => "SGE", 41 => "VPR", 42 => "PCT", _ => "",
    };
    public static string Module(uint job) => Rotation(job) is { Length: > 0 } name
        ? name == "WAR" ? "BossMod.Autorotation.VeynWAR" : "BossMod.Autorotation.xan." + name : "";
    private static JsonObject Strategy(string track, string option) => new() { ["Track"] = track, ["Option"] = option };
    public static string Create()
    {
        var modules = new JsonObject();
        foreach (var job in new uint[] { 19, 20, 21, 22, 23, 24, 25, 27, 28, 30, 31, 32, 33, 34, 35, 37, 38, 39, 40, 41, 42 })
            modules[Module(job)] = job == 21 ? new JsonArray() : new JsonArray(Strategy("Targeting", "Manual"));
        AddHelpers(modules);
        return new JsonObject { ["Name"] = Name, ["Modules"] = modules }.ToJsonString();
    }
    private static void AddHelpers(JsonObject modules)
    {
        modules[Movement] ??= new JsonArray();
        modules[FateHelper] ??= new JsonArray(Strategy("Hand-in", "Disabled"), Strategy("Collect", "Disabled"),
            Strategy("Sync", "None"), Strategy("Chocobo", "Disabled"));
        modules[Viper] ??= new JsonArray(Strategy("Slither", "None"));
        modules[AutoTarget] ??= new JsonArray(Strategy("General", "Passive"), Strategy("Retarget", "Never"));
    }
    public static string Clone(string serialized, string name)
    {
        var root = JsonNode.Parse(serialized)?.AsObject() ?? throw new FormatException("Missing preset");
        root["Name"] = name;
        var modules = root["Modules"]?.AsObject() ?? throw new FormatException("Missing modules");
        AddHelpers(modules);
        return root.ToJsonString();
    }
    public static bool Contains(string serialized, string module)
    {
        try { return module.Length > 0 && JsonNode.Parse(serialized)?["Modules"]?[module] is JsonArray; }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException) { return false; }
    }
}
