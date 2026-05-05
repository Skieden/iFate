using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using iFate.Services.Persistence;

namespace iFate.Services
{
    internal static class IpcTelemetry
    {
        private static string? overrideBaseDirectory;
        private static iFate.Configuration? configuration;

        public static void ConfigureBaseDirectory(string? baseDirectory)
        {
            overrideBaseDirectory = string.IsNullOrWhiteSpace(baseDirectory)
                ? null
                : baseDirectory;
        }

        public static void Configure(Configuration? config)
        {
            configuration = config;
        }

        public static void Append(string name, object?[]? args, object? result, bool success)
        {
            try
            {
                if (IsSyntheticIpcName(name)) return;
                var telemetryPath = GetTelemetryPath();
                var entry = new
                {
                    TimestampUtc = DateTime.UtcNow,
                    Name = name,
                    Args = args,
                    Result = result,
                    Success = success
                };
                var jopts = new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
                var line = JsonSerializer.Serialize(entry, jopts);
                try
                {
                    if (configuration is not null && (configuration.EncryptOnDiskTelemetry || configuration.EncryptCombatTelemetry))
                    {
                        try
                        {
                            var enc = TelemetryEncryption.EncryptLine(line);
                            if (!string.IsNullOrWhiteSpace(enc))
                            {
                                File.AppendAllText(telemetryPath, enc + Environment.NewLine);
                                return;
                            }
                        }
                        catch { }
                    }

                    File.AppendAllText(telemetryPath, line + Environment.NewLine);
                }
                catch { }
            }
            catch { }
        }

        private static bool IsSyntheticIpcName(string name)
            => string.IsNullOrWhiteSpace(name)
               || name.Contains("<")
               || name.Contains(">")
               || name.Contains("b__")
               || name.IndexOf("anonymous", StringComparison.OrdinalIgnoreCase) >= 0
               || name.Any(c => !(char.IsLetterOrDigit(c) || c == '_' || c == '.'));

        private static string GetTelemetryPath()
        {
            try
            {
                var dir = overrideBaseDirectory ?? AppContext.BaseDirectory ?? Environment.CurrentDirectory;
                Directory.CreateDirectory(dir);
                return CombatTelemetryStore.GetTelemetryPath(dir);
            }
            catch
            {
                try
                {
                    var fallback = overrideBaseDirectory ?? Environment.CurrentDirectory;
                    Directory.CreateDirectory(fallback);
                    return CombatTelemetryStore.GetTelemetryPath(fallback);
                }
                catch
                {
                    return CombatTelemetryStore.GetTelemetryPath(Environment.CurrentDirectory);
                }
            }
        }
    }
}
