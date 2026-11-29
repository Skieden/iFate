using iFate.Services.Combat;
using Xunit;

namespace iFate.Tests;

public sealed class InstalledPluginManifestResolverTests
{
    [Fact]
    public void ResolveLatest_PicksHighestVersionManifest()
    {
        var tempRoot = CreateTempRoot();
        try
        {
            WriteManifest(tempRoot, "BossModReborn", "7.4.5.16", "BossMod Reborn");
            WriteManifest(tempRoot, "BossModReborn", "7.4.5.17", "BossMod Reborn");

            var resolver = new InstalledPluginManifestResolver(tempRoot);

            var installation = resolver.ResolveLatest("BossModReborn");

            Assert.NotNull(installation);
            Assert.Equal("BossModReborn", installation!.InternalName);
            Assert.Equal("BossMod Reborn", installation.DisplayName);
            Assert.Equal("7.4.5.17", installation.EffectiveVersion);
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void ResolveAll_ReturnsOnlyRequestedPluginFamilies()
    {
        var tempRoot = CreateTempRoot();
        try
        {
            WriteManifest(tempRoot, "BossModReborn", "7.4.5.17", "BossMod Reborn");
            WriteManifest(tempRoot, "WrathCombo", "1.0.3.25", "Wrath Combo");
            WriteManifest(tempRoot, "Questionable", "14.206.63.0", "Questionable");

            var resolver = new InstalledPluginManifestResolver(tempRoot);

            var installations = resolver.ResolveAll("BossModReborn", "WrathCombo");

            Assert.Collection(
                installations,
                installation =>
                {
                    Assert.Equal("BossModReborn", installation.InternalName);
                    Assert.Equal("7.4.5.17", installation.EffectiveVersion);
                },
                installation =>
                {
                    Assert.Equal("WrathCombo", installation.InternalName);
                    Assert.Equal("1.0.3.25", installation.EffectiveVersion);
                });
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    private static string CreateTempRoot()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "iFate-InstalledPluginManifestResolverTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        return tempRoot;
    }

    private static void WriteManifest(string installedPluginsRoot, string internalName, string version, string displayName)
    {
        var versionDirectory = Path.Combine(installedPluginsRoot, internalName, version);
        Directory.CreateDirectory(versionDirectory);
        var manifestPath = Path.Combine(versionDirectory, $"{internalName}.json");
        File.WriteAllText(
            manifestPath,
            $$"""
            {
              "InternalName": "{{internalName}}",
              "Name": "{{displayName}}",
              "EffectiveVersion": "{{version}}",
              "InstalledFromUrl": "https://example.test/pluginmaster.json",
              "IsThirdParty": true
            }
            """);
    }
}
