using System.Collections;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Dalamud.Plugin;
using Newtonsoft.Json;

namespace iFate.Services;

internal static class NormalPluginInstaller
{
    private static int installing;
    private static object? Read(object value, string name) => value.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(value)
        ?? value.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(value);
    private static object Service(Assembly assembly, Type type)
        => assembly.GetType("Dalamud.Service`1")!.MakeGenericType(type).GetMethod("GetNullable", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [Type.Missing])
            ?? throw new InvalidOperationException($"Dalamud service {type.Name} unavailable");
    private static async Task Await(object task) => await ((Task)task).ConfigureAwait(false);
    public static string DisableLegacyDevLocations(IDalamudPluginInterface pi)
    {
        if (pi.IsDev) return "Dev migration not needed";
        try
        {
            var assembly = typeof(IDalamudPluginInterface).Assembly;
            var configuration = Service(assembly, assembly.GetType("Dalamud.Configuration.Internal.DalamudConfiguration")!);
            var locations = (IEnumerable)Read(configuration, "DevPluginLoadLocations")!;
            var count = 0;
            foreach (var location in locations.Cast<object>())
            {
                var path = Read(location, "Path")?.ToString();
                if (path is null || !(Path.GetFileName(path).Equals("iFate.dll", StringComparison.OrdinalIgnoreCase)
                    || Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar)).Equals("iFate", StringComparison.OrdinalIgnoreCase))) continue;
                location.GetType().GetProperty("IsEnabled")!.SetValue(location, false); count++;
            }
            configuration.GetType().GetMethod("QueueSave")!.Invoke(configuration, []);
            return $"Normal installation disabled {count} legacy iFate dev load location(s).";
        }
        catch (Exception ex) { return "Dev-location cleanup: " + ex.GetBaseException().Message; }
    }
    /// <summary>Only the installer's own staging file (%LOCALAPPDATA%\iFateInstaller\&lt;version&gt;\iFate.zip) may be installed via CLI.</summary>
    public static bool IsTrustedPackagePath(string packagePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(packagePath) || !Path.IsPathFullyQualified(packagePath)) return false;
            var root = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "iFateInstaller"))
                .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(packagePath);
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(full).Equals("iFate.zip", StringComparison.OrdinalIgnoreCase)) return false;
            var relative = full[root.Length..].Split(Path.DirectorySeparatorChar);
            var file = new FileInfo(full);
            return relative.Length == 2 && file.Exists && !file.Attributes.HasFlag(FileAttributes.ReparsePoint)
                && file.Directory is { } dir && !dir.Attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch { return false; }
    }

    public static void Begin(IDalamudPluginInterface pi, string packagePath, string hash, string requestId)
    {
        if (Interlocked.CompareExchange(ref installing, 1, 0) != 0) throw new InvalidOperationException("An installation is already running.");
        var resultPath = Path.Combine(pi.ConfigDirectory.FullName, "install-result.json");
        var ownId = pi.WorkingPluginId;
        _ = Task.Run(async () =>
        {
            object? old = null; MethodInfo? load = null; object? reason = null;
            try
            {
                await Task.Delay(500).ConfigureAwait(false); // Let the command callback leave the plugin before unloading it.
                if (new FileInfo(packagePath).Length is 0 or > 33554432)
                    throw new InvalidDataException("Invalid installer package size.");
                var bytes = await File.ReadAllBytesAsync(packagePath).ConfigureAwait(false);
                if (bytes.Length > 32 * 1024 * 1024 || !Convert.ToHexString(SHA256.HashData(bytes)).Equals(hash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Installer package hash/size mismatch.");
                // Use the same path, duplicate-entry, expansion-size and payload
                // checks as offline installation before unloading the current plugin.
                var manifestJson = InstallerPayload.Validate(bytes).ToJsonString();
                var assembly = typeof(IDalamudPluginInterface).Assembly;
                var managerType = assembly.GetType("Dalamud.Plugin.Internal.PluginManager")!;
                var manager = Service(assembly, managerType);
                var list = ((IEnumerable)Read(manager, "InstalledPlugins")!).Cast<object>().ToArray();
                old = list.FirstOrDefault(p => Equals(Read(p, "EffectiveWorkingPluginId"), ownId)) ?? throw new InvalidOperationException("Current iFate registration missing.");
                using (var incoming = JsonDocument.Parse(manifestJson))
                {
                    var incomingVersion = incoming.RootElement.GetProperty("AssemblyVersion").GetString()!;
                    if (Read(old, "IsDev") is not true && InstallerPayload.IsSameVersion(incomingVersion, Read(old, "EffectiveVersion")?.ToString() ?? ""))
                    {
                        var currentPath = pi.AssemblyLocation.FullName;
                        if (!InstallerPayload.InstalledFilesMatch(bytes, Path.GetDirectoryName(currentPath)!))
                            throw new InvalidDataException("Same-version package differs from installed files. Publish a higher version; refusing destructive in-place replacement.");
                        AtomicFile.WriteAllText(resultPath, System.Text.Json.JsonSerializer.Serialize(new { Id = requestId, Success = true,
                            Path = currentPath, Version = incomingVersion, IsDev = false, AlreadyInstalled = true }));
                        return;
                    }
                }
                var configuration = Service(assembly, assembly.GetType("Dalamud.Configuration.Internal.DalamudConfiguration")!);
                const string repositoryUrl = "http://127.0.0.1:45973/pluginmaster.json";
                var repos = (IList)Read(manager, "Repos")!;
                var repository = repos.Cast<object>().FirstOrDefault(r => Equals(Read(r, "PluginMasterUrl"), repositoryUrl));
                if (repository is null)
                {
                    var repoType = assembly.GetType("Dalamud.Plugin.Internal.Types.PluginRepository")!;
                    var ctor = repoType.GetConstructors().Single(c => c.GetParameters().Length == 3);
                    repository = ctor.Invoke([Service(assembly, ctor.GetParameters()[0].ParameterType), repositoryUrl, true]);
                    await Await(repoType.GetMethod("ReloadAsync")!.Invoke(repository, [])!).ConfigureAwait(false);
                    repos.Add(repository);
                }
                else await Await(repository.GetType().GetMethod("ReloadAsync")!.Invoke(repository, [])!).ConfigureAwait(false);
                var repoSettings = (IList)Read(configuration, "ThirdRepoList")!;
                if (!repoSettings.Cast<object>().Any(r => Equals(Read(r, "Url"), repositoryUrl)))
                {
                    var setting = Activator.CreateInstance(repoSettings.GetType().GetGenericArguments()[0])!;
                    setting.GetType().GetProperty("Url")!.SetValue(setting, repositoryUrl);
                    setting.GetType().GetProperty("IsEnabled")!.SetValue(setting, true);
                    repoSettings.Add(setting);
                }
                configuration.GetType().GetMethod("QueueSave")!.Invoke(configuration, []);
                var remoteType = assembly.GetType("Dalamud.Plugin.Internal.Types.Manifest.RemotePluginManifest")!;
                var remote = JsonConvert.DeserializeObject(manifestJson, remoteType)!;
                remoteType.GetProperty("SourceRepo")!.SetValue(remote, repository);
                var install = managerType.GetMethod("InstallPluginInternalAsync", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?? throw new NotSupportedException("Installed Dalamud does not expose the verified normal installer contract.");
                reason = Enum.Parse(install.GetParameters()[2].ParameterType, "Installer");
                load = old.GetType().GetMethod("LoadAsync");
                var isDev = Read(old, "IsDev") is true;
                if (isDev)
                {
                    old.GetType().GetProperty("StartOnBoot")?.SetValue(old, false);
                    old.GetType().GetProperty("AutomaticReload")?.SetValue(old, false);
                    configuration.GetType().GetMethod("QueueSave")!.Invoke(configuration, []);
                }
                if (Read(old, "IsLoaded") is true)
                {
                    var unload = old.GetType().GetMethod("UnloadAsync")!;
                    await Await(unload.Invoke(old, [unload.GetParameters()[0].DefaultValue])!).ConfigureAwait(false);
                }
                using var stream = new MemoryStream(bytes);
                var installTask = (Task)install.Invoke(manager, [remote, false, reason, stream, old])!;
                await installTask.ConfigureAwait(false);
                var installed = installTask.GetType().GetProperty("Result")!.GetValue(installTask)!;
                var dll = (FileInfo)Read(installed, "DllFile")!;
                if (Read(installed, "IsDev") is true || Read(installed, "IsLoaded") is not true)
                    throw new InvalidOperationException("Dalamud did not report a loaded normal installation.");
                AtomicFile.WriteAllText(resultPath, System.Text.Json.JsonSerializer.Serialize(new { Id = requestId, Success = true, Path = dll.FullName, Version = Read(installed, "EffectiveVersion")?.ToString(), IsDev = false }));
            }
            catch (Exception ex)
            {
                string? rollback = null;
                if (old is not null && load is not null && reason is not null)
                {
                    try { await Await(load.Invoke(old, [reason, false, CancellationToken.None])!).ConfigureAwait(false); rollback = "Previous plugin reloaded"; }
                    catch (Exception recovery) { rollback = "Previous files preserved; recovery: " + recovery.GetBaseException().Message; }
                }
                AtomicFile.WriteAllText(resultPath, System.Text.Json.JsonSerializer.Serialize(new { Id = requestId, Success = false, Error = ex.GetBaseException().Message, Rollback = rollback }));
            }
            finally { Volatile.Write(ref installing, 0); }
        });
    }
}
