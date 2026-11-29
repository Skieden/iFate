using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using iFate.Services;

const string BaseUrl = "http://127.0.0.1:45973/";
string Option(string name, string fallback)
{
    var index = Array.IndexOf(args, name);
    return index < 0 ? fallback : index + 1 < args.Length && !args[index + 1].StartsWith("--")
        ? Path.GetFullPath(args[index + 1]) : throw new ArgumentException("Missing value for " + name);
}
var appRoot = Option("--xl-root", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher"));
var pluginDirectory = Option("--plugin-dir", Path.Combine(appRoot, "installedPlugins"));
var configPath = Option("--config", Path.Combine(appRoot, "dalamudConfig.json"));
var controlDir = Path.Combine(appRoot, "pluginConfigs", "iFate");
var helperRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "iFateInstaller");
byte[] package;
using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("iFate.Package")!)
using (var memory = new MemoryStream()) { resource.CopyTo(memory); package = memory.ToArray(); }
JsonObject manifest = InstallerPayload.Validate(package); byte[] icon;
using (var zip = new ZipArchive(new MemoryStream(package)))
{
    using var image = zip.GetEntry("images/icon.png")!.Open(); using var memory = new MemoryStream(); image.CopyTo(memory); icon = memory.ToArray();
}
var version = manifest["AssemblyVersion"]!.GetValue<string>();
manifest["DownloadLinkInstall"] = BaseUrl + "latest.zip";
manifest["DownloadLinkUpdate"] = BaseUrl + "latest.zip";
manifest["IconUrl"] = BaseUrl + "icon.png";
var repo = Encoding.UTF8.GetBytes(new JsonArray(manifest).ToJsonString());
if (args.Contains("--serve")) { await Serve(); return; }
try
{
    Console.WriteLine($"iFate {version} normal-folder installer");
    if (args.Contains("--help"))
    {
        Console.WriteLine("Windows x64; XIVLauncher/Dalamud API 15 required. No separate .NET install or administrator rights needed.");
        Console.WriteLine("Default: live upgrade when iFate is loaded; first installation while the game is closed; repository setup instructions for a running game without iFate.");
        Console.WriteLine("Options: --verify-package; --xl-root <XIVLauncher-data-folder>; --plugin-dir <normal-plugin-folder>; --config <dalamudConfig.json>.");
        return;
    }
    if (args.Contains("--verify-package"))
    {
        Console.WriteLine($"Package verified: {package.Length:N0} bytes; SHA256 {Convert.ToHexString(SHA256.HashData(package))}"); return;
    }
    if (!File.Exists(configPath)) throw new InvalidOperationException("Dalamud configuration not found. Install/run XIVLauncher with Dalamud first, or use --xl-root/--config for a custom location.");
    Directory.CreateDirectory(helperRoot);
    using var installLock = new FileStream(Path.Combine(helperRoot, "install.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    var helperDir = Path.Combine(helperRoot, version); Directory.CreateDirectory(helperDir);
    var helper = Path.Combine(helperDir, "Install-iFate.exe");
    var source = Environment.ProcessPath!;
    var helperNeedsUpdate = !Path.GetFullPath(source).Equals(Path.GetFullPath(helper), StringComparison.OrdinalIgnoreCase)
        && (!File.Exists(helper) || !SHA256.HashData(File.ReadAllBytes(source)).SequenceEqual(SHA256.HashData(File.ReadAllBytes(helper))));
    using (var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(2) })
    {
        bool ready;
        try { ready = InstallerPayload.RepositoryMatches(await probe.GetStringAsync(BaseUrl + "pluginmaster.json"), version); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { ready = false; }
        if (!ready || helperNeedsUpdate)
        {
            var pidFile = Path.Combine(helperRoot, "repository-process.json");
            if (File.Exists(pidFile))
            {
                try
                {
                    var previous = JsonNode.Parse(File.ReadAllText(pidFile))!;
                    using var old = Process.GetProcessById(previous["Pid"]!.GetValue<int>());
                    var actual = old.MainModule?.FileName;
                    if (actual is not null && actual.Equals(previous["Path"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase)
                        && Path.GetFullPath(actual).StartsWith(Path.GetFullPath(helperRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                        && Path.GetFileName(actual) == "Install-iFate.exe" && old.Id != Environment.ProcessId)
                    { old.Kill(); await old.WaitForExitAsync(); }
                }
                catch (ArgumentException) { } catch (InvalidOperationException) { }
            }
            // Stop the recorded server before replacing its executable on Windows.
            if (helperNeedsUpdate)
            {
                for (var attempt = 0; ; attempt++)
                {
                    try { File.Copy(source, helper, true); break; }
                    catch (IOException ex) when (attempt < 9 && (ex.HResult & 0xFFFF) is 32 or 33)
                    { await Task.Delay(100); } // Bounded Windows image-handle release, not a running game-state poll.
                }
            }
            // A persistent helper must not inherit a CLI caller's output handles;
            // otherwise captured installer output stays open after installation exits.
            var server = Process.Start(new ProcessStartInfo(helper, "--serve")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = helperDir,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            })!;
            server.StandardInput.Close();
            server.BeginOutputReadLine(); server.BeginErrorReadLine();
            File.WriteAllText(pidFile, new JsonObject { ["Pid"] = server.Id, ["Path"] = helper }.ToJsonString());
        }
        Exception? error = null;
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try { var response = await probe.GetStringAsync(BaseUrl + "pluginmaster.json"); if (!InstallerPayload.RepositoryMatches(response, version)) throw new InvalidDataException("A different repository version is using port 45973; close that iFate repository helper first."); error = null; break; }
            catch (Exception ex) { error = ex; await Task.Delay(300); }
        }
        if (error is not null) throw error;
        var servedPackage = await probe.GetByteArrayAsync(BaseUrl + "latest.zip");
        if (!SHA256.HashData(servedPackage).SequenceEqual(SHA256.HashData(package)))
            throw new InvalidDataException("The local repository package does not match this installer.");
        if (!(await probe.GetByteArrayAsync(BaseUrl + "icon.png")).SequenceEqual(icon))
            throw new InvalidDataException("The local repository icon does not match this installer.");
    }
    var gameRunning = new[] { "ffxiv_dx11", "ffxiv" }.Any(name =>
    {
        var processes = Process.GetProcessesByName(name);
        try { return processes.Length > 0; }
        finally { foreach (var process in processes) process.Dispose(); }
    });
    JsonObject? status = null;
    if (gameRunning && Directory.Exists(controlDir))
    {
        try { status = await Request(new JsonObject { ["Action"] = "status" }, "control-response.json", TimeSpan.FromSeconds(4)); }
        catch (OperationCanceledException) { }
    }
    if (status?["InstallBridge"]?.GetValue<int>() != 1)
    {
        if (gameRunning)
        {
            Console.WriteLine("First-time live setup: add this custom repository in Dalamud settings, then install iFate from the plugin installer:");
            Console.WriteLine(InstallerPayload.RepositoryUrl);
            Console.WriteLine("The package and icon are ready locally. iFate has NOT been loaded yet. Alternatively, close the game and run this installer again for automatic installation.");
            Environment.ExitCode = 2;
            if (!Console.IsInputRedirected) { Console.WriteLine("Press Enter to close this window; the repository helper will stay available."); Console.ReadLine(); }
            return;
        }
        var path = InstallerPayload.InstallOffline(package, pluginDirectory, configPath);
        Console.WriteLine("Installed to normal plugin folder: " + path);
        Console.WriteLine("Start FFXIV through XIVLauncher with Dalamud enabled to load iFate. Combat automation remains off until you configure and start it.");
        File.WriteAllText(Path.Combine(helperRoot, "last-install.json"), new JsonObject { ["Success"] = true, ["Loaded"] = false, ["RequiresGameStart"] = true, ["Path"] = path, ["Version"] = version }.ToJsonString());
        return;
    }
    var resume = status["Running"]?.GetValue<bool>() == true;
    var loadedPath = status["PluginPath"]?.GetValue<string>();
    if (loadedPath is not null && File.Exists(Path.ChangeExtension(loadedPath, ".json")))
    {
        var installedManifest = JsonNode.Parse(File.ReadAllText(Path.ChangeExtension(loadedPath, ".json")));
        if (installedManifest?["InstalledFromUrl"]?.GetValue<string>() == InstallerPayload.RepositoryUrl
            && InstallerPayload.IsSameVersion(version, installedManifest["AssemblyVersion"]?.GetValue<string>() ?? ""))
        {
            if (status["LoadedCopies"]?.GetValue<int>() != 1 || !InstallerPayload.InstalledFilesMatch(package, Path.GetDirectoryName(loadedPath)!))
                throw new InvalidOperationException("Same-version installation differs or has duplicate loaded copies. Refusing to replace a loaded folder with itself; use a newer release for repair.");
            Console.WriteLine("This exact iFate version is already installed and loaded. No unload or reinstall was performed.");
            File.WriteAllText(Path.Combine(helperRoot, "last-install.json"), new JsonObject { ["Success"] = true, ["AlreadyInstalled"] = true,
                ["Path"] = loadedPath, ["Version"] = version, ["IsDev"] = false }.ToJsonString());
            return;
        }
    }
    var packagePath = Path.Combine(helperDir, "iFate.zip"); File.WriteAllBytes(packagePath, package);
    Console.WriteLine("Local repository ready. Asking Dalamud to install to installedPlugins...");
    var result = await Request(new JsonObject { ["Action"] = "install", ["PackagePath"] = packagePath,
        ["Sha256"] = Convert.ToHexString(SHA256.HashData(package)) }, "install-result.json", TimeSpan.FromSeconds(120));
    if (result["Success"]?.GetValue<bool>() != true) throw new InvalidOperationException(result.ToJsonString());
    if (resume) await Request(new JsonObject { ["Action"] = "start" }, "control-response.json", TimeSpan.FromSeconds(30));
    var loaded = await Request(new JsonObject { ["Action"] = "status" }, "control-response.json", TimeSpan.FromSeconds(30));
    if (loaded["LoadedCopies"]!.GetValue<int>() != 1) throw new InvalidOperationException("Expected exactly one loaded iFate copy.");
    if (result["IsDev"]?.GetValue<bool>() != false || result["Version"]?.GetValue<string>() != version
        || !string.Equals(loaded["PluginPath"]?.GetValue<string>(), result["Path"]?.GetValue<string>(), StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Dalamud did not confirm the expected normal installation and loaded path.");
    Console.WriteLine("Installed and loaded: " + result["Path"]!.GetValue<string>());
    Console.WriteLine("One normal plugin copy is loaded. Existing settings were retained.");
    File.WriteAllText(Path.Combine(helperRoot, "last-install.json"), result.ToJsonString());
}
catch (Exception ex) { Console.Error.WriteLine("Installation failed: " + ex.Message); Environment.ExitCode = 1; }

async Task<JsonObject> Request(JsonObject request, string responseName, TimeSpan timeout)
{
    var id = Guid.NewGuid().ToString(); request["Id"] = id;
    using var signal = new SemaphoreSlim(0);
    using var watcher = new FileSystemWatcher(controlDir, responseName) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
    void Wake() { try { signal.Release(); } catch (ObjectDisposedException) { } }
    watcher.Changed += (_, _) => Wake(); watcher.Created += (_, _) => Wake(); watcher.Renamed += (_, _) => Wake(); watcher.EnableRaisingEvents = true;
    var temporary = Path.Combine(controlDir, "installer-request-" + id + ".tmp");
    File.WriteAllText(temporary, request.ToJsonString()); File.Move(temporary, Path.Combine(controlDir, "control-request.json"), true);
    using var cancel = new CancellationTokenSource(timeout);
    while (true)
    {
        try
        {
            var file = Path.Combine(controlDir, responseName);
            if (File.Exists(file) && JsonNode.Parse(File.ReadAllText(file)) is JsonObject response && response["Id"]?.GetValue<string>() == id) return response;
        }
        catch (IOException) { } catch (JsonException) { }
        await signal.WaitAsync(cancel.Token);
    }
}
async Task Serve()
{
    var listener = new TcpListener(IPAddress.Loopback, 45973); listener.Start();
    while (true)
    {
        var socket = await listener.AcceptTcpClientAsync();
        _ = Task.Run(async () =>
        {
            using (socket)
            try
            {
                using var network = socket.GetStream(); using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                using var reader = new StreamReader(network, Encoding.ASCII, false, 1024, true);
                var request = await reader.ReadLineAsync(cancel.Token); var path = request?.Split(' ').ElementAtOrDefault(1);
                for (var count = 0; count < 32; count++) if (string.IsNullOrEmpty(await reader.ReadLineAsync(cancel.Token))) break;
                var body = path switch { "/pluginmaster.json" => repo, "/latest.zip" => package, "/icon.png" => icon, _ => Array.Empty<byte>() };
                var header = Encoding.ASCII.GetBytes($"HTTP/1.1 {(body.Length > 0 ? "200 OK" : "404 Not Found")}\r\nContent-Length: {body.Length}\r\nContent-Type: {(path == "/pluginmaster.json" ? "application/json" : path == "/icon.png" ? "image/png" : "application/octet-stream")}\r\nConnection: close\r\n\r\n");
                await network.WriteAsync(header, cancel.Token); await network.WriteAsync(body, cancel.Token);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException) { }
        });
    }
}
