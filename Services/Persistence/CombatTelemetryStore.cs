namespace iFate.Services.Persistence;

internal sealed class CombatTelemetryStore
{
    public const string TelemetryFileName = "combat_telemetry.jsonl";
    public const string SummaryFileName = "combat_telemetry_summary.json";
    private const string LegacyTelemetryFileName = "ipc_telemetry.jsonl";
    private const string LegacySummaryFileName = "ipc_telemetry_summary.json";

    private readonly string configDirectory;

    public CombatTelemetryStore(string configDirectory)
    {
        this.configDirectory = string.IsNullOrWhiteSpace(configDirectory)
            ? Environment.CurrentDirectory
            : configDirectory;
        Directory.CreateDirectory(this.configDirectory);
    }

    public string ConfigDirectory => this.configDirectory;

    public string TelemetryPath => GetTelemetryPath(this.configDirectory);

    public string SummaryPath => GetSummaryPath(this.configDirectory);

    public void MigrateFromLegacy()
    {
        this.MigrateFile(LegacyTelemetryFileName, this.TelemetryPath);
        this.MigrateFile(LegacySummaryFileName, this.SummaryPath);
    }

    public void MigrateToEncrypted(Configuration? config)
    {
        try
        {
            if (config is null) return;
            if (!(config.EncryptOnDiskTelemetry || config.EncryptCombatTelemetry)) return;

            var path = this.TelemetryPath;
            if (!File.Exists(path)) return;

            var lines = File.ReadAllLines(path);
            var anyChange = false;
            var outLines = new List<string>(lines.Length);
            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                // If already encrypted, keep as-is
                if (TelemetryEncryption.TryDecryptLine(line, out var _))
                {
                    outLines.Add(line);
                    continue;
                }

                // Try parse as JSON to decide whether to encrypt; if not JSON, leave it
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(line);
                    var enc = TelemetryEncryption.EncryptLine(line);
                    if (!string.IsNullOrWhiteSpace(enc))
                    {
                        outLines.Add(enc);
                        anyChange = true;
                        continue;
                    }
                }
                catch
                {
                    // not JSON, keep original
                }

                outLines.Add(line);
            }

            if (!anyChange) return;

            var tmp = path + ".tmp";
            File.WriteAllLines(tmp, outLines);
            try { File.Replace(tmp, path, null); } catch { try { File.Copy(tmp, path, overwrite: true); File.Delete(tmp); } catch { } }
        }
        catch
        {
        }
    }

    public void MigrateToEncrypted(bool encryptCombatTelemetry, bool encryptOnDiskTelemetry)
    {
        try
        {
            if (!(encryptCombatTelemetry || encryptOnDiskTelemetry)) return;

            var path = this.TelemetryPath;
            if (!File.Exists(path)) return;

            var lines = File.ReadAllLines(path);
            var anyChange = false;
            var outLines = new List<string>(lines.Length);
            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (TelemetryEncryption.TryDecryptLine(line, out var _))
                {
                    outLines.Add(line);
                    continue;
                }

                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(line);
                    if (encryptCombatTelemetry || encryptOnDiskTelemetry)
                    {
                        var enc = TelemetryEncryption.EncryptLine(line);
                        if (!string.IsNullOrWhiteSpace(enc))
                        {
                            outLines.Add(enc);
                            anyChange = true;
                            continue;
                        }
                    }
                }
                catch
                {
                }

                outLines.Add(line);
            }

            if (!anyChange) return;

            var tmp = path + ".tmp";
            File.WriteAllLines(tmp, outLines);
            try { File.Replace(tmp, path, null); } catch { try { File.Copy(tmp, path, overwrite: true); File.Delete(tmp); } catch { } }
        }
        catch
        {
        }
    }

    public static string GetTelemetryPath(string baseDirectory)
        => Path.Combine(baseDirectory, TelemetryFileName);

    public static string GetSummaryPath(string baseDirectory)
        => Path.Combine(baseDirectory, SummaryFileName);

    public static string? TryGetLegacyTelemetryPath(string baseDirectory)
        => TryGetLegacyPath(baseDirectory, LegacyTelemetryFileName);

    public static string? TryGetLegacySummaryPath(string baseDirectory)
        => TryGetLegacyPath(baseDirectory, LegacySummaryFileName);

    private void MigrateFile(string legacyFileName, string targetPath)
    {
        try
        {
            if (File.Exists(targetPath))
            {
                return;
            }

            var legacyPath = TryGetLegacyPath(this.configDirectory, legacyFileName);
            if (legacyPath is null || !File.Exists(legacyPath))
            {
                return;
            }

            File.Copy(legacyPath, targetPath, overwrite: false);
        }
        catch
        {
        }
    }

    private static string? TryGetLegacyPath(string baseDirectory, string fileName)
    {
        try
        {
            var appBase = AppContext.BaseDirectory ?? Environment.CurrentDirectory;
            var candidates = new[]
            {
                Path.Combine(baseDirectory, "third_party", "Questionable", fileName),
                Path.Combine(appBase, "third_party", "Questionable", fileName),
                Path.Combine(Path.GetFullPath(Path.Combine(appBase, "..", "..", "..")), "third_party", "Questionable", fileName),
                Path.Combine(Environment.CurrentDirectory, "third_party", "Questionable", fileName),
            };

            foreach (var candidate in candidates)
            {
                var fullPath = Path.GetFullPath(candidate);
                if (File.Exists(fullPath))
                {
                    return fullPath;
                }
            }
        }
        catch
        {
        }

        return null;
    }
}