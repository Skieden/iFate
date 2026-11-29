using Newtonsoft.Json;
using System.Text.Json.Nodes;

namespace iFate.Services;

/// <summary>Independent plan snapshots. Never capture transaction recovery, commands or run history.</summary>
public static class FarmingPlanProfiles
{
    private static readonly HashSet<string> Excluded = new(StringComparer.Ordinal)
    {
        "History", "OccultJobRecovery", "PostRunCommands", "StaffCommands", "StaffCloseGame", "FinishAction",
        "FeedThavnairianOnion", "ExtractEquippedMateria", "MateriaExtractionsPerRun",
    };

    public static FarmingPlanProfile Capture(string name, FarmingRunSettings settings)
    {
        name = name.Trim();
        if (name.Length is < 1 or > 64) throw new ArgumentException("Use 1–64 characters for the profile name.", nameof(name));
        var json = JsonNode.Parse(JsonConvert.SerializeObject(settings))!.AsObject();
        foreach (var nameToRemove in Excluded) json.Remove(nameToRemove);
        var payload = json.ToJsonString();
        if (payload.Length > 128000) throw new ArgumentException("Plan is too large to save as a profile.");
        return new() { Name = name, PlanJson = payload };
    }

    public static FarmingRunSettings Read(FarmingPlanProfile profile, FarmingRunSettings current)
    {
        if (profile.PlanJson is null || profile.PlanJson.Length > 128000) throw new ArgumentException("Invalid farming profile.");
        var payload = JsonNode.Parse(profile.PlanJson)?.AsObject() ?? throw new ArgumentException("Invalid farming profile.");
        // Reject injected recovery/runtime fields, even in manually edited profiles.
        foreach (var nameToRemove in Excluded) payload.Remove(nameToRemove);
        var result = JsonConvert.DeserializeObject<FarmingRunSettings>(payload.ToJsonString(), new FarmingRunSettingsConverter())
            ?? throw new ArgumentException("Invalid farming profile.");
        result.History = current.History;
        result.OccultJobRecovery = current.OccultJobRecovery;
        result.PostRunCommands = current.PostRunCommands;
        result.StaffCommands = current.StaffCommands;
        result.StaffCloseGame = current.StaffCloseGame;
        result.FinishAction = current.FinishAction;
        result.FeedThavnairianOnion = current.FeedThavnairianOnion;
        result.ExtractEquippedMateria = current.ExtractEquippedMateria;
        result.MateriaExtractionsPerRun = current.MateriaExtractionsPerRun;
        return result;
    }
}
