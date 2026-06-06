using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Forms;

namespace iFate.Installer;

internal static class Program
{
    private const string PluginInternalName = "iFate";
    private const string PluginDllName = "iFate.dll";
    private const string DalamudConfigFileName = "dalamudConfig.json";
    private const string LauncherConfigFileName = "launcherConfigV3.json";
    private const string PayloadResourceName = "InstallerPayload.latest.zip";
    private const int AttachParentProcess = -1;

    private const string StringListTypeName = "System.Collections.Generic.List`1[[System.String, System.Private.CoreLib]], System.Private.CoreLib";
    private const string DevPluginSettingsDictionaryTypeName = "System.Collections.Generic.Dictionary`2[[System.String, System.Private.CoreLib],[Dalamud.Configuration.Internal.DevPluginSettings, Dalamud]], System.Private.CoreLib";
    private const string DevPluginSettingsTypeName = "Dalamud.Configuration.Internal.DevPluginSettings, Dalamud";
    private const string DevPluginLocationListTypeName = "System.Collections.Generic.List`1[[Dalamud.Configuration.DevPluginLocationSettings, Dalamud]], System.Private.CoreLib";
    private const string DevPluginLocationTypeName = "Dalamud.Configuration.DevPluginLocationSettings, Dalamud";

    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        InstallerOptions options;
        try
        {
            options = InstallerOptions.Parse(args);
        }
        catch (Exception ex)
        {
            return ShowFailure(ex.Message, ex, noUi: false);
        }

        BindConsoleIfRequested(options);

        try
        {
            var result = Install(options);
            ShowSuccess(result, options.NoUi);
            return 0;
        }
        catch (Exception ex)
        {
            return ShowFailure("Installation failed.", ex, options.NoUi);
        }
    }

    private static InstallationResult Install(InstallerOptions options)
    {
        var detectedRoots = FindDalamudRoots();
        var installRoot = ResolveInstallRoot(options.RootPath, detectedRoots);
        var dalamudConfigPath = Path.Combine(installRoot, DalamudConfigFileName);
        if (!File.Exists(dalamudConfigPath))
        {
            throw new InvalidOperationException($"Could not find {DalamudConfigFileName} under {installRoot}.");
        }

        var installDllPath = ResolvePluginDllPath(installRoot, dalamudConfigPath);
        var installDirectory = Path.GetDirectoryName(installDllPath)
            ?? throw new InvalidOperationException("Could not determine the target plugin directory.");

        var extractedFiles = 0;
        ConfigUpdateResult configUpdate;
        if (options.DryRun)
        {
            configUpdate = SimulateConfigUpdate(dalamudConfigPath, installDllPath);
        }
        else
        {
            Directory.CreateDirectory(installDirectory);
            extractedFiles = ExtractEmbeddedPayload(installDirectory);
            configUpdate = UpdateDalamudConfig(dalamudConfigPath, installDllPath);
        }

        var launcherConfigPath = Path.Combine(installRoot, LauncherConfigFileName);
        var launcherAddonEnabled = TryReadLauncherAddonEnabled(launcherConfigPath);

        return new InstallationResult(
            installRoot,
            installDirectory,
            installDllPath,
            extractedFiles,
            configUpdate,
            launcherAddonEnabled,
            options.DryRun,
            detectedRoots);
    }

    private static string ResolveInstallRoot(string? explicitRoot, IReadOnlyList<string> detectedRoots)
    {
        if (!string.IsNullOrWhiteSpace(explicitRoot))
        {
            var fullPath = Path.GetFullPath(explicitRoot);
            if (!Directory.Exists(fullPath))
            {
                throw new DirectoryNotFoundException($"Specified root does not exist: {fullPath}");
            }

            return fullPath;
        }

        if (detectedRoots.Count == 0)
        {
            throw new InvalidOperationException(
                "Could not detect a Dalamud/XIVLauncher installation. Use --root <path> to point the installer at a folder containing dalamudConfig.json.");
        }

        return detectedRoots[0];
    }

    private static List<string> FindDalamudRoots()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(appData) || !Directory.Exists(appData))
        {
            return [];
        }

        return Directory.EnumerateDirectories(appData, "XIVLauncher*", SearchOption.TopDirectoryOnly)
            .Where(path => File.Exists(Path.Combine(path, DalamudConfigFileName)))
            .OrderByDescending(path => string.Equals(Path.GetFileName(path), "XIVLauncher", StringComparison.OrdinalIgnoreCase))
            .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string ResolvePluginDllPath(string installRoot, string dalamudConfigPath)
    {
        try
        {
            var configRoot = ParseJsonObject(File.ReadAllText(dalamudConfigPath));
            var existingPath = FindExistingPluginPath(configRoot);
            if (!string.IsNullOrWhiteSpace(existingPath) && IsPathUnderRoot(existingPath, installRoot))
            {
                return existingPath;
            }
        }
        catch
        {
            // Fall through to the default dev-plugin path when the current config cannot be parsed.
        }

        return Path.Combine(installRoot, "addon", "Hooks", "dev", PluginInternalName, PluginDllName);
    }

    private static bool IsPathUnderRoot(string path, string root)
    {
        try
        {
            var fullPath = Path.GetFullPath(path);
            var fullRoot = Path.GetFullPath(root)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            return fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static string? FindExistingPluginPath(JsonObject configRoot)
    {
        if (configRoot["DevPluginLoadLocations"] is JsonObject loadLocationsObject
            && loadLocationsObject["$values"] is JsonArray loadLocations)
        {
            foreach (var location in loadLocations.OfType<JsonObject>())
            {
                var path = GetString(location["Path"]);
                if (IsPluginDllPath(path))
                {
                    return path;
                }
            }
        }

        if (configRoot["DevPluginSettings"] is JsonObject devSettings)
        {
            foreach (var property in devSettings)
            {
                if (property.Key.StartsWith('$'))
                {
                    continue;
                }

                if (IsPluginDllPath(property.Key))
                {
                    return property.Key;
                }
            }
        }

        return null;
    }

    private static bool IsPluginDllPath(string? path)
        => !string.IsNullOrWhiteSpace(path)
            && string.Equals(Path.GetFileName(path), PluginDllName, StringComparison.OrdinalIgnoreCase);

    private static int ExtractEmbeddedPayload(string installDirectory)
    {
        using var payloadStream = Assembly.GetExecutingAssembly().GetManifestResourceStream(PayloadResourceName)
            ?? throw new InvalidOperationException($"Embedded payload {PayloadResourceName} was not found.");
        using var archive = new ZipArchive(payloadStream, ZipArchiveMode.Read, leaveOpen: false);

        var extractedFiles = 0;
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
            {
                continue;
            }

            var destinationPath = Path.GetFullPath(Path.Combine(installDirectory, entry.FullName));
            if (!destinationPath.StartsWith(Path.GetFullPath(installDirectory), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Payload entry {entry.FullName} escapes the install directory.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            entry.ExtractToFile(destinationPath, overwrite: true);
            extractedFiles++;
        }

        return extractedFiles;
    }

    private static ConfigUpdateResult SimulateConfigUpdate(string dalamudConfigPath, string installDllPath)
    {
        var configRoot = ParseJsonObject(File.ReadAllText(dalamudConfigPath));
        var pluginTestEnabledBefore = TryGetBoolean(configRoot["DoPluginTest"]) == true;
        var originalJson = configRoot.ToJsonString();
        ApplyDalamudConfigChanges(configRoot, installDllPath);
        var updatedJson = configRoot.ToJsonString();
        return new ConfigUpdateResult(updatedJson != originalJson, BackupPath: null, PluginTestEnabledBefore: pluginTestEnabledBefore);
    }

    private static ConfigUpdateResult UpdateDalamudConfig(string dalamudConfigPath, string installDllPath)
    {
        var originalJson = File.ReadAllText(dalamudConfigPath);
        var originalConfig = ParseJsonObject(originalJson);
        var originalNormalized = originalConfig.ToJsonString();
        var configRoot = ParseJsonObject(originalJson);
        var pluginTestEnabledBefore = TryGetBoolean(configRoot["DoPluginTest"]) == true;

        ApplyDalamudConfigChanges(configRoot, installDllPath);

        var updatedNormalized = configRoot.ToJsonString();
        var updatedJson = configRoot.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        if (string.Equals(originalNormalized, updatedNormalized, StringComparison.Ordinal))
        {
            return new ConfigUpdateResult(Changed: false, BackupPath: null, PluginTestEnabledBefore: pluginTestEnabledBefore);
        }

        var backupPath = BuildBackupPath(dalamudConfigPath);
        File.Copy(dalamudConfigPath, backupPath, overwrite: false);
        File.WriteAllText(dalamudConfigPath, updatedJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return new ConfigUpdateResult(Changed: true, BackupPath: backupPath, PluginTestEnabledBefore: pluginTestEnabledBefore);
    }

    private static void ApplyDalamudConfigChanges(JsonObject configRoot, string installDllPath)
    {
        configRoot["DoPluginTest"] = true;

        var seenPlugins = EnsureTypedList(configRoot, "SeenPluginInternalName", StringListTypeName);
        AddUniqueString(seenPlugins, PluginInternalName);

        var devPluginSettings = EnsureTypedObject(configRoot, "DevPluginSettings", DevPluginSettingsDictionaryTypeName);
        var devPluginEntry = AddOrUpdateDevPluginSetting(devPluginSettings, installDllPath);
        devPluginEntry["StartOnBoot"] = true;
        if (devPluginEntry["NotifyForErrors"] is null)
        {
            devPluginEntry["NotifyForErrors"] = true;
        }

        if (devPluginEntry["AutomaticReloading"] is null)
        {
            devPluginEntry["AutomaticReloading"] = false;
        }

        if (string.IsNullOrWhiteSpace(GetString(devPluginEntry["WorkingPluginId"])))
        {
            devPluginEntry["WorkingPluginId"] = Guid.NewGuid().ToString();
        }

        EnsureTypedList(devPluginEntry, "DismissedValidationProblems", StringListTypeName);

        var loadLocations = EnsureTypedList(configRoot, "DevPluginLoadLocations", DevPluginLocationListTypeName);
        AddOrUpdateDevPluginLoadLocation(loadLocations, installDllPath);
    }

    private static JsonObject AddOrUpdateDevPluginSetting(JsonObject devPluginSettings, string installDllPath)
    {
        JsonObject? selectedEntry = null;
        var duplicateKeys = new List<string>();

        foreach (var property in devPluginSettings.ToList())
        {
            if (property.Key.StartsWith('$'))
            {
                continue;
            }

            if (!IsPluginDllPath(property.Key))
            {
                continue;
            }

            if (string.Equals(property.Key, installDllPath, StringComparison.OrdinalIgnoreCase))
            {
                selectedEntry = property.Value as JsonObject;
            }
            else
            {
                duplicateKeys.Add(property.Key);
            }
        }

        foreach (var key in duplicateKeys)
        {
            devPluginSettings.Remove(key);
        }

        if (selectedEntry is null)
        {
            selectedEntry = new JsonObject();
            devPluginSettings[installDllPath] = selectedEntry;
        }

        selectedEntry["$type"] = DevPluginSettingsTypeName;
        return selectedEntry;
    }

    private static void AddOrUpdateDevPluginLoadLocation(JsonArray loadLocations, string installDllPath)
    {
        JsonObject? selectedLocation = null;
        var duplicateIndexes = new List<int>();

        for (var index = 0; index < loadLocations.Count; index++)
        {
            if (loadLocations[index] is not JsonObject location)
            {
                continue;
            }

            var path = GetString(location["Path"]);
            if (!IsPluginDllPath(path))
            {
                continue;
            }

            if (selectedLocation is null)
            {
                selectedLocation = location;
            }
            else
            {
                duplicateIndexes.Add(index);
            }
        }

        for (var i = duplicateIndexes.Count - 1; i >= 0; i--)
        {
            loadLocations.RemoveAt(duplicateIndexes[i]);
        }

        if (selectedLocation is null)
        {
            selectedLocation = new JsonObject
            {
                ["$type"] = DevPluginLocationTypeName,
            };
            loadLocations.Add(selectedLocation);
        }

        selectedLocation["$type"] = DevPluginLocationTypeName;
        selectedLocation["Path"] = installDllPath;
        selectedLocation["IsEnabled"] = true;
    }

    private static JsonObject ParseJsonObject(string json)
        => JsonNode.Parse(json)?.AsObject()
            ?? throw new InvalidOperationException("The target JSON file could not be parsed as an object.");

    private static JsonObject EnsureTypedObject(JsonObject root, string propertyName, string typeName)
    {
        if (root[propertyName] is JsonObject existing)
        {
            existing["$type"] = typeName;
            return existing;
        }

        var created = new JsonObject
        {
            ["$type"] = typeName,
        };
        root[propertyName] = created;
        return created;
    }

    private static JsonArray EnsureTypedList(JsonObject root, string propertyName, string typeName)
    {
        if (root[propertyName] is JsonObject existing)
        {
            existing["$type"] = typeName;
            if (existing["$values"] is JsonArray existingValues)
            {
                return existingValues;
            }

            var recreatedValues = new JsonArray();
            existing["$values"] = recreatedValues;
            return recreatedValues;
        }

        var values = new JsonArray();
        root[propertyName] = new JsonObject
        {
            ["$type"] = typeName,
            ["$values"] = values,
        };
        return values;
    }

    private static void AddUniqueString(JsonArray values, string value)
    {
        foreach (var item in values)
        {
            if (string.Equals(GetString(item), value, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        values.Add(value);
    }

    private static string? GetString(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }

        try
        {
            return node.GetValue<string>();
        }
        catch
        {
            return null;
        }
    }

    private static bool? TryGetBoolean(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }

        try
        {
            return node.GetValue<bool>();
        }
        catch
        {
            var stringValue = GetString(node);
            if (bool.TryParse(stringValue, out var parsed))
            {
                return parsed;
            }

            return null;
        }
    }

    private static bool? TryReadLauncherAddonEnabled(string launcherConfigPath)
    {
        if (!File.Exists(launcherConfigPath))
        {
            return null;
        }

        try
        {
            var configRoot = ParseJsonObject(File.ReadAllText(launcherConfigPath));
            return TryGetBoolean(configRoot["InGameAddonEnabled"]);
        }
        catch
        {
            return null;
        }
    }

    private static string BuildBackupPath(string dalamudConfigPath)
    {
        var directory = Path.GetDirectoryName(dalamudConfigPath)
            ?? throw new InvalidOperationException("Could not determine the Dalamud config directory.");
        var fileName = $"dalamudConfig.ifate-installer-backup-{DateTime.Now:yyyyMMdd-HHmmss}.json";
        return Path.Combine(directory, fileName);
    }

    private static void ShowSuccess(InstallationResult result, bool noUi)
    {
        var builder = new StringBuilder();
        builder.AppendLine(result.DryRun ? "iFate installer dry run completed." : "iFate installed successfully.");
        builder.AppendLine();
        builder.AppendLine($"Dalamud root: {result.InstallRoot}");
        builder.AppendLine($"Plugin folder: {result.InstallDirectory}");
        builder.AppendLine($"Plugin DLL: {result.PluginDllPath}");

        if (!result.DryRun)
        {
            builder.AppendLine($"Files written: {result.ExtractedFileCount}");
        }

        if (result.ConfigUpdate.Changed)
        {
            builder.AppendLine($"Dalamud config updated: {Path.Combine(result.InstallRoot, DalamudConfigFileName)}");
            if (!string.IsNullOrWhiteSpace(result.ConfigUpdate.BackupPath))
            {
                builder.AppendLine($"Config backup: {result.ConfigUpdate.BackupPath}");
            }
        }
        else
        {
            builder.AppendLine("Dalamud config was already up to date.");
        }

        if (result.ConfigUpdate.PluginTestEnabledBefore == false)
        {
            builder.AppendLine("Plugin testing was enabled so the dev-plugin install can load.");
        }

        if (result.LauncherAddonEnabled == false)
        {
            builder.AppendLine();
            builder.AppendLine("Warning: Dalamud is disabled in launcherConfigV3.json. Enable Dalamud in XIVLauncher before expecting iFate to load.");
        }

        if (result.DetectedRoots.Count > 1)
        {
            builder.AppendLine();
            builder.AppendLine("Detected Dalamud roots:");
            foreach (var root in result.DetectedRoots)
            {
                builder.AppendLine($"- {root}");
            }
        }

        if (!result.DryRun)
        {
            builder.AppendLine();
            builder.AppendLine("Restart XIVLauncher or reload Dalamud plugins if the game is already running.");
        }

        ShowMessage("iFate Installer", builder.ToString(), MessageBoxIcon.Information, noUi);
    }

    private static int ShowFailure(string message, Exception? exception, bool noUi)
    {
        var builder = new StringBuilder();
        builder.AppendLine(message);
        if (exception is not null)
        {
            builder.AppendLine();
            builder.AppendLine(exception.Message);
        }

        builder.AppendLine();
        builder.AppendLine("Usage: iFate.Installer.exe [--root <path>] [--dry-run] [--no-ui]");
        ShowMessage("iFate Installer", builder.ToString(), MessageBoxIcon.Error, noUi);
        return 1;
    }

    private static void ShowMessage(string title, string message, MessageBoxIcon icon, bool noUi)
    {
        if (noUi)
        {
            if (icon == MessageBoxIcon.Error)
            {
                Console.Error.WriteLine(message);
            }
            else
            {
                Console.WriteLine(message);
            }

            return;
        }

        MessageBox.Show(message, title, MessageBoxButtons.OK, icon);
    }

    private static void BindConsoleIfRequested(InstallerOptions options)
    {
        if (!options.NoUi)
        {
            return;
        }

        _ = AttachConsole(AttachParentProcess) || AllocConsole();
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AllocConsole();

    private sealed record InstallerOptions(string? RootPath, bool DryRun, bool NoUi)
    {
        public static InstallerOptions Parse(string[] args)
        {
            string? rootPath = null;
            var dryRun = false;
            var noUi = false;

            for (var index = 0; index < args.Length; index++)
            {
                switch (args[index])
                {
                    case "--dry-run":
                        dryRun = true;
                        break;
                    case "--no-ui":
                        noUi = true;
                        break;
                    case "--root":
                        if (index + 1 >= args.Length)
                        {
                            throw new ArgumentException("--root requires a path argument.");
                        }

                        rootPath = args[++index];
                        break;
                    default:
                        throw new ArgumentException($"Unknown argument: {args[index]}");
                }
            }

            return new InstallerOptions(rootPath, dryRun, noUi);
        }
    }

    private sealed record InstallationResult(
        string InstallRoot,
        string InstallDirectory,
        string PluginDllPath,
        int ExtractedFileCount,
        ConfigUpdateResult ConfigUpdate,
        bool? LauncherAddonEnabled,
        bool DryRun,
        IReadOnlyList<string> DetectedRoots);

    private sealed record ConfigUpdateResult(bool Changed, string? BackupPath, bool PluginTestEnabledBefore);
}
