using System.IO.Compression;
using System.Text.Json.Nodes;
using iFate.Services;
using Xunit;

public sealed class InstallerPayloadTests
{
    private static byte[] Package(string? extra = null, int api = 15)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            using (var writer = new StreamWriter(zip.CreateEntry("iFate.json").Open()))
                writer.Write(new JsonObject { ["InternalName"] = "iFate", ["AssemblyVersion"] = "1.7.19.0", ["DalamudApiLevel"] = api }.ToJsonString());
            foreach (var path in new[] { "iFate.dll", "iFate.Core.dll", "iFate.Runtime.dll", "images/icon.png" })
                using (var writer = new StreamWriter(zip.CreateEntry(path).Open())) writer.Write("fixture");
            if (extra is not null) using (var writer = new StreamWriter(zip.CreateEntry(extra).Open())) writer.Write("fixture");
        }
        return stream.ToArray();
    }
    [Theory] [InlineData("../outside.dll")] [InlineData("/outside.dll")] [InlineData("C:/outside.dll")]
    [InlineData("images/../../outside.dll")] [InlineData("IFATE.DLL")]
    public void UnsafeAndDuplicateEntriesAreRejectedBeforeWriting(string entry)
        => Assert.Throws<InvalidDataException>(() => InstallerPayload.Validate(Package(entry)));

    [Fact] public void IncompatibleApiIsRejected()
        => Assert.Throws<InvalidDataException>(() => InstallerPayload.Validate(Package(api: 14)));

    [Fact] public void ExcessiveArchiveEntriesAreRejected()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
            for (var i = 0; i < 257; i++) zip.CreateEntry("entry-" + i);
        Assert.Throws<InvalidDataException>(() => InstallerPayload.Validate(stream.ToArray()));
    }

    [Fact] public void RepositoryRequiresExactIdentityAndVersion()
    {
        Assert.True(InstallerPayload.RepositoryMatches("[{\"InternalName\":\"iFate\",\"AssemblyVersion\":\"1.7.19.0\",\"DalamudApiLevel\":15}]", "1.7.19.0"));
        Assert.False(InstallerPayload.RepositoryMatches("[{\"InternalName\":\"Other\",\"AssemblyVersion\":\"1.7.19.0\",\"DalamudApiLevel\":15}]", "1.7.19.0"));
        Assert.False(InstallerPayload.RepositoryMatches("[{\"InternalName\":\"iFate\",\"AssemblyVersion\":\"1.7.19.01\",\"DalamudApiLevel\":15}]", "1.7.19.0"));
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void CleanMachineOfflineInstallUsesChosenPathsAndRetainsHostSettings(bool typed)
    {
        var root = Path.Combine(Path.GetTempPath(), "ifate-installer-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var configPath = Path.Combine(root, "custom-config.json");
            var oldRepos = new JsonArray(new JsonObject { ["Url"] = "https://example.com/repo", ["IsEnabled"] = true });
            var config = new JsonObject { ["UnrelatedSetting"] = 42 };
            config["ThirdRepoList"] = typed ? new JsonObject { ["$type"] = "fixture", ["$values"] = oldRepos } : oldRepos;
            File.WriteAllText(configPath, config.ToJsonString());
            var pluginDir = Path.Combine(root, "custom normal plugins");
            var path = InstallerPayload.InstallOffline(Package(), pluginDir, configPath);
            Assert.Equal(Path.Combine(pluginDir, "iFate", "1.7.19.0", "iFate.dll"), path);
            Assert.True(File.Exists(path));
            Assert.True(InstallerPayload.InstalledFilesMatch(Package(), Path.GetDirectoryName(path)!));
            File.WriteAllText(path, "changed fixture");
            Assert.False(InstallerPayload.InstalledFilesMatch(Package(), Path.GetDirectoryName(path)!));
            Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "images", "icon.png")));
            var saved = JsonNode.Parse(File.ReadAllText(configPath))!;
            Assert.Equal(42, saved["UnrelatedSetting"]!.GetValue<int>());
            var repos = typed ? saved["ThirdRepoList"]!["$values"]!.AsArray() : saved["ThirdRepoList"]!.AsArray();
            Assert.Equal(2, repos.Count);
            Assert.Equal(InstallerPayload.RepositoryUrl, repos[1]!["Url"]!.GetValue<string>());
            Assert.Single(Directory.GetFiles(root, "*.bak"));
            Assert.Throws<IOException>(() => InstallerPayload.InstallOffline(Package(), pluginDir, configPath));
        }
        finally { Directory.Delete(root, true); }
    }
}
