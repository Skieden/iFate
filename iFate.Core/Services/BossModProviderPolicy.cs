namespace iFate.Services;

public static class BossModProviderPolicy
{
    public static bool CanUse(IEnumerable<(string Name, bool Loaded)> plugins)
    {
        var bossModLoaded = false;
        foreach (var plugin in plugins)
        {
            if (!plugin.Loaded) continue;
            if (plugin.Name == "BossModReborn") return false;
            if (plugin.Name == "BossMod") bossModLoaded = true;
        }
        return bossModLoaded;
    }
}
