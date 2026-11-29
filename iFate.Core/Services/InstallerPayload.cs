using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Security.Cryptography;

namespace iFate.Services;

public static class InstallerPayload
{
    public const string RepositoryUrl = "http://127.0.0.1:45973/pluginmaster.json";

    public static bool IsSameVersion(string incoming, string installed)
        => Version.TryParse(incoming, out var next) && Version.TryParse(installed, out var current) && next == current;

    public static bool InstalledFilesMatch(byte[] bytes, string directory)
    {
        var expected = Validate(bytes);
        var manifestPath = Path.Combine(directory, "iFate.json");
        if (!File.Exists(manifestPath)) return false;
        var installed = JsonNode.Parse(File.ReadAllText(manifestPath));
        if (installed?["InternalName"]?.GetValue<string>() != "iFate"
            || !IsSameVersion(expected["AssemblyVersion"]!.GetValue<string>(), installed["AssemblyVersion"]?.GetValue<string>() ?? "")) return false;
        using var zip = new ZipArchive(new MemoryStream(bytes));
        foreach (var entry in zip.Entries)
        {
            if (entry.FullName.EndsWith('/') || entry.FullName == "iFate.json") continue;
            var root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var path = Path.GetFullPath(Path.Combine(root, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return false;
            if (!File.Exists(path) || new FileInfo(path).Length != entry.Length) return false;
            using var source = entry.Open(); using var actual = File.OpenRead(path);
            if (!SHA256.HashData(source).SequenceEqual(SHA256.HashData(actual))) return false;
        }
        return true;
    }

    public static JsonObject Validate(byte[] bytes)
    {
        if (bytes.Length is 0 or > 33554432) throw new InvalidDataException("Invalid package size.");
        using var zip = new ZipArchive(new MemoryStream(bytes));
        if (zip.Entries.Count > 256) throw new InvalidDataException("Package contains too many entries.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long size = 0;
        foreach (var entry in zip.Entries)
        {
            var path = entry.FullName.Replace('\\', '/');
            if (path.StartsWith('/') || path.Contains(':') || path.Split('/').Any(p => p is "." or "..") || !names.Add(path))
                throw new InvalidDataException("Unsafe or duplicate package path.");
            size += entry.Length;
            if (size > 67108864) throw new InvalidDataException("Expanded package is too large.");
        }
        foreach (var required in new[] { "iFate.json", "iFate.dll", "iFate.Core.dll", "iFate.Runtime.dll", "images/icon.png" })
            if (zip.GetEntry(required) is not { Length: > 0 }) throw new InvalidDataException("Missing package file: " + required);
        using var reader = new StreamReader(zip.GetEntry("iFate.json")!.Open());
        var manifest = JsonNode.Parse(reader.ReadToEnd())?.AsObject() ?? throw new InvalidDataException("Missing manifest.");
        if (manifest["InternalName"]?.GetValue<string>() != "iFate" || manifest["DalamudApiLevel"]?.GetValue<int>() != 15
            || !Version.TryParse(manifest["AssemblyVersion"]?.GetValue<string>(), out var version) || version.Revision < 0)
            throw new InvalidDataException("This installer requires a versioned API-15 iFate package.");
        return manifest;
    }

    public static bool RepositoryMatches(string json, string version)
        => JsonNode.Parse(json) is JsonArray entries && entries.OfType<JsonObject>().Any(e =>
            e["InternalName"]?.GetValue<string>() == "iFate" && e["AssemblyVersion"]?.GetValue<string>() == version
            && e["DalamudApiLevel"]?.GetValue<int>() == 15);

    // Caller must ensure the game is closed. Never modify the host config during live installation.
    public static string InstallOffline(byte[] bytes, string pluginDirectory, string configPath)
    {
        var manifest = Validate(bytes);
        var version = manifest["AssemblyVersion"]!.GetValue<string>();
        var root = Path.GetFullPath(Path.Combine(pluginDirectory, "iFate"));
        var target = Path.Combine(root, version);
        if (Directory.Exists(target)) throw new IOException("This version already exists. Use the live installer or Dalamud to update/reload it.");
        var config = JsonNode.Parse(File.ReadAllText(configPath))!.AsObject();
        JsonArray repositories;
        if (config["ThirdRepoList"] is JsonObject typed)
            repositories = typed["$values"] as JsonArray ?? throw new InvalidDataException("Invalid repository settings.");
        else if (config["ThirdRepoList"] is JsonArray array) repositories = array;
        else { repositories = new JsonArray(); config["ThirdRepoList"] = repositories; }
        var repo = repositories.OfType<JsonObject>().FirstOrDefault(e => e["Url"]?.GetValue<string>() == RepositoryUrl);
        if (repo is null) repositories.Add(new JsonObject { ["Url"] = RepositoryUrl, ["IsEnabled"] = true });
        else repo["IsEnabled"] = true;
        var devLocations = config["DevPluginLoadLocations"] as JsonArray
            ?? (config["DevPluginLoadLocations"] as JsonObject)?["$values"] as JsonArray;
        if (devLocations is not null)
            foreach (var location in devLocations.OfType<JsonObject>())
            {
                var path = location["Path"]?.GetValue<string>();
                if (path is not null && (Path.GetFileName(path.TrimEnd('/', '\\')).Equals("iFate", StringComparison.OrdinalIgnoreCase)
                    || Path.GetFileName(path).Equals("iFate.dll", StringComparison.OrdinalIgnoreCase))) location["IsEnabled"] = false;
            }
        var id = Guid.NewGuid();
        if (Directory.Exists(root))
            foreach (var previous in Directory.GetFiles(root, "iFate.json", SearchOption.AllDirectories))
            {
                var old = JsonNode.Parse(File.ReadAllText(previous));
                if (Guid.TryParse(old?["WorkingPluginId"]?.GetValue<string>(), out var existing) && existing != Guid.Empty) { id = existing; break; }
            }
        manifest["WorkingPluginId"] = id.ToString(); manifest["InstalledFromUrl"] = RepositoryUrl;
        manifest["Disabled"] = false; manifest["Testing"] = false;
        manifest["IconUrl"] = "http://127.0.0.1:45973/icon.png";
        Directory.CreateDirectory(root);
        var staging = Path.Combine(root, ".install-" + Guid.NewGuid().ToString("N"));
        var backup = configPath + ".ifate-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + ".bak";
        try
        {
            ZipFile.ExtractToDirectory(new MemoryStream(bytes), staging);
            File.WriteAllText(Path.Combine(staging, "iFate.json"), manifest.ToJsonString());
            File.Copy(configPath, backup, false);
            var temporary = configPath + ".ifate-" + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temporary, config.ToJsonString());
            File.Move(temporary, configPath, true);
            try { Directory.Move(staging, target); }
            catch { File.Copy(backup, configPath, true); throw; }
        }
        finally { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
        return Path.Combine(target, "iFate.dll");
    }
}
