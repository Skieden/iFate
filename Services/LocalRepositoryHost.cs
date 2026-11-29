using System.Diagnostics;
using System.Reflection;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace iFate.Services;

internal static class LocalRepositoryHost
{
    public static async Task EnsureAsync(IDalamudPluginInterface pi, IFramework framework, IPluginLog log, CancellationToken cancellation)
    {
        if (pi.IsDev) return;
        var version = Assembly.GetExecutingAssembly().GetName().Version!.ToString();
        var helper = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "iFateInstaller", version, "Install-iFate.exe");
        if (!File.Exists(helper)) return;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
            try
            {
                var response = await http.GetStringAsync("http://127.0.0.1:45973/pluginmaster.json", cancellation).ConfigureAwait(false);
                if (!response.Contains(version, StringComparison.Ordinal)) log.Warning("The local iFate repository helper has a different version; run the latest installer to update it.");
                return;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellation.IsCancellationRequested) { }
            cancellation.ThrowIfCancellationRequested();
            var process = Process.Start(new ProcessStartInfo(helper, "--serve") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(helper) })!;
            var record = System.Text.Json.JsonSerializer.Serialize(new { Pid = process.Id, Path = helper });
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(helper))!, "repository-process.json"), record);
            // Helper readiness is bounded startup work, not an ongoing game-state poll.
            for (var attempt = 0; attempt < 10; attempt++)
            {
                try
                {
                    _ = await http.GetStringAsync("http://127.0.0.1:45973/pluginmaster.json", cancellation).ConfigureAwait(false);
                    await framework.RunOnFrameworkThread(() => log.Information("{IconStatus}", InstallerIconCache.Refresh(pi))).ConfigureAwait(false);
                    return;
                }
                catch (HttpRequestException) { await Task.Delay(200, cancellation).ConfigureAwait(false); }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex) { log.Warning(ex, "Could not start the local iFate repository helper."); }
    }
}
