using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using iFate.Services.Persistence;

namespace iFate.Services
{
    internal static class IpcTelemetry
    {
        private static readonly object appendLock = new();
        private static readonly JsonSerializerOptions SerializerOptions = new()
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        };
        private static string? overrideBaseDirectory;
        private static iFate.Configuration? configuration;
        private static string? cachedTelemetryPath;
        private static string? cachedTelemetryBaseDirectory;

        public static void ConfigureBaseDirectory(string? baseDirectory)
        {
            overrideBaseDirectory = string.IsNullOrWhiteSpace(baseDirectory)
                ? null
                : baseDirectory;
            cachedTelemetryPath = null;
            cachedTelemetryBaseDirectory = null;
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
                var line = JsonSerializer.Serialize(entry, SerializerOptions);
                try
                {
                    if (configuration is not null && (configuration.EncryptOnDiskTelemetry || configuration.EncryptCombatTelemetry))
                    {
                        try
                        {
                            var enc = TelemetryEncryption.EncryptLine(line);
                            if (!string.IsNullOrWhiteSpace(enc))
                            {
                                lock (appendLock)
                                {
                                    File.AppendAllText(telemetryPath, enc + Environment.NewLine);
                                }
                                return;
                            }
                        }
                        catch { }
                    }

                    lock (appendLock)
                    {
                        File.AppendAllText(telemetryPath, line + Environment.NewLine);
                    }
                }
                catch { }
            }
            catch { }
        }

        private static bool IsSyntheticIpcName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)
                || name.Contains("<")
                || name.Contains(">")
                || name.Contains("b__")
                || name.IndexOf("anonymous", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            foreach (var c in name)
            {
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '.'))
                {
                    return true;
                }
            }

            return false;
        }

        private static string GetTelemetryPath()
        {
            try
            {
                var dir = overrideBaseDirectory ?? AppContext.BaseDirectory ?? Environment.CurrentDirectory;
                if (cachedTelemetryPath is not null
                    && cachedTelemetryBaseDirectory is not null
                    && string.Equals(cachedTelemetryBaseDirectory, dir, StringComparison.Ordinal))
                {
                    return cachedTelemetryPath;
                }

                Directory.CreateDirectory(dir);
                cachedTelemetryBaseDirectory = dir;
                cachedTelemetryPath = CombatTelemetryStore.GetTelemetryPath(dir);
                return cachedTelemetryPath;
            }
            catch
            {
                try
                {
                    var fallback = overrideBaseDirectory ?? Environment.CurrentDirectory;
                    if (cachedTelemetryPath is not null
                        && cachedTelemetryBaseDirectory is not null
                        && string.Equals(cachedTelemetryBaseDirectory, fallback, StringComparison.Ordinal))
                    {
                        return cachedTelemetryPath;
                    }

                    Directory.CreateDirectory(fallback);
                    cachedTelemetryBaseDirectory = fallback;
                    cachedTelemetryPath = CombatTelemetryStore.GetTelemetryPath(fallback);
                    return cachedTelemetryPath;
                }
                catch
                {
                    var current = Environment.CurrentDirectory;
                    if (cachedTelemetryPath is not null
                        && cachedTelemetryBaseDirectory is not null
                        && string.Equals(cachedTelemetryBaseDirectory, current, StringComparison.Ordinal))
                    {
                        return cachedTelemetryPath;
                    }

                    cachedTelemetryBaseDirectory = current;
                    cachedTelemetryPath = CombatTelemetryStore.GetTelemetryPath(current);
                    return cachedTelemetryPath;
                }
            }
        }
    }
}
