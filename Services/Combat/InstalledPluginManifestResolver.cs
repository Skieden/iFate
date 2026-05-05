using System.Text.Json;

namespace iFate.Services.Combat;

public sealed class InstalledPluginManifestResolver
{
    private readonly string installedPluginsRoot;

    public InstalledPluginManifestResolver(string? installedPluginsRoot = null)
    {
        if (!string.IsNullOrWhiteSpace(installedPluginsRoot))
        {
            this.installedPluginsRoot = installedPluginsRoot;
            return;
        }

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        this.installedPluginsRoot = string.IsNullOrWhiteSpace(appData)
            ? Path.Combine(Environment.CurrentDirectory, "installedPlugins")
            : Path.Combine(appData, "XIVLauncher", "installedPlugins");
    }

    public IReadOnlyList<CombatBackendInstallation> ResolveAll(params string[] internalNames)
    {
        if (internalNames.Length == 0 || !Directory.Exists(this.installedPluginsRoot))
        {
            return Array.Empty<CombatBackendInstallation>();
        }

        var results = new List<CombatBackendInstallation>();
        foreach (var internalName in internalNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var pluginRoot = Path.Combine(this.installedPluginsRoot, internalName);
            if (!Directory.Exists(pluginRoot))
            {
                continue;
            }

            foreach (var versionDirectory in Directory.EnumerateDirectories(pluginRoot))
            {
                var manifestPath = Path.Combine(versionDirectory, $"{internalName}.json");
                if (!File.Exists(manifestPath))
                {
                    continue;
                }

                if (TryReadInstallation(manifestPath, internalName, Path.GetFileName(versionDirectory), out var installation))
                {
                    results.Add(installation);
                }
            }
        }

        return results
            .OrderBy(installation => installation.InternalName, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(installation => ParseVersion(installation.EffectiveVersion))
            .ToArray();
    }

    public CombatBackendInstallation? ResolveLatest(string internalName)
        => this.ResolveAll(internalName)
            .FirstOrDefault(installation => string.Equals(installation.InternalName, internalName, StringComparison.OrdinalIgnoreCase));

    private static bool TryReadInstallation(string manifestPath, string fallbackInternalName, string fallbackVersion, out CombatBackendInstallation installation)
    {
        try
        {
            using var stream = File.OpenRead(manifestPath);
            using var document = JsonDocument.Parse(stream);
            var root = document.RootElement;

            var internalName = root.TryGetProperty("InternalName", out var internalNameElement)
                ? internalNameElement.GetString()
                : null;
            var displayName = root.TryGetProperty("Name", out var nameElement)
                ? nameElement.GetString()
                : null;
            var effectiveVersion = root.TryGetProperty("EffectiveVersion", out var versionElement)
                ? versionElement.GetString()
                : null;
            var installedFromUrl = root.TryGetProperty("InstalledFromUrl", out var urlElement)
                ? urlElement.GetString()
                : null;
            var isThirdParty = root.TryGetProperty("IsThirdParty", out var thirdPartyElement)
                && thirdPartyElement.ValueKind == JsonValueKind.True;

            installation = new CombatBackendInstallation(
                internalName?.Trim() ?? fallbackInternalName,
                displayName?.Trim() ?? fallbackInternalName,
                effectiveVersion?.Trim() ?? fallbackVersion,
                installedFromUrl?.Trim() ?? string.Empty,
                manifestPath,
                isThirdParty);
            return true;
        }
        catch
        {
            installation = default!;
            return false;
        }
    }

    private static Version ParseVersion(string? version)
        => Version.TryParse(version, out var parsedVersion)
            ? parsedVersion
            : new Version(0, 0);
}