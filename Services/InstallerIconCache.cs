using System.Collections;
using System.Reflection;
using Dalamud.Plugin;

namespace iFate.Services;

internal static class InstallerIconCache
{
    private static IDictionary? GetMap()
    {
        var assembly = typeof(IDalamudPluginInterface).Assembly;
        var cacheType = assembly.GetType("Dalamud.Interface.Internal.Windows.PluginImageCache");
        var service = assembly.GetType("Dalamud.Service`1");
        if (cacheType is null || service is null) return null;
        var getter = service.MakeGenericType(cacheType).GetMethod("GetNullable", BindingFlags.Public | BindingFlags.Static);
        if (getter is null) return null;
        var cache = getter.Invoke(null, [Type.Missing]);
        return cacheType.GetField("pluginIconMap", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(cache) as IDictionary;
    }
    public static string Refresh(IDalamudPluginInterface pi)
    {
        try
        {
            var file = Path.Combine(pi.AssemblyLocation.DirectoryName!, "images", "icon.png");
            if (!File.Exists(file)) return "Installer icon file missing";
            var map = GetMap();
            if (map is null) return "Installer icon cache unavailable";
            // Invalidate only iFate's stale placeholder, not other plugins' images.
            map.Remove(pi.WorkingPluginId.ToString()); map.Remove(pi.InternalName);
            return "Installer icon placeholder invalidated: " + file;
        }
        catch (Exception ex) { return "Installer icon refresh: " + ex.GetBaseException().Message; }
    }
    public static string Describe(IDalamudPluginInterface pi)
    {
        try
        {
            var map = GetMap();
            var entry = map?[pi.WorkingPluginId.ToString()] ?? map?[pi.InternalName];
            return entry?.GetType().GetProperty("Texture")?.GetValue(entry) is not null
                ? "Installer icon texture loaded" : "Installer icon awaiting plugin-list draw";
        }
        catch (Exception ex) { return ex.GetBaseException().Message; }
    }
}
