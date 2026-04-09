using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Collections.Generic;

namespace iFate.Services
{
    internal sealed class QuestionableUpdater
    {
        private readonly string repoRoot;

        public QuestionableUpdater(string repoRoot)
        {
            this.repoRoot = repoRoot ?? Environment.CurrentDirectory;
        }

        public string UpdateFromInstalledPlugin()
        {
            // Common installed plugins base path
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var basePath = Path.Combine(appData, "XIVLauncher", "installedPlugins", "Questionable");
            if (!Directory.Exists(basePath))
            {
                return string.Empty;
            }

            // pick most recent directory name by lexicographic sort (version folders)
            var dirs = Directory.GetDirectories(basePath).OrderByDescending(d => d).ToArray();
            if (dirs.Length == 0) return string.Empty;
            var chosen = dirs[0];

            var sourceDlls = new[] { "Questionable.dll", "WrathCombo.API.dll" };
            var targetDir = Path.Combine(this.repoRoot, "third_party", "Questionable");
            Directory.CreateDirectory(targetDir);

            var copied = new List<string>();
            foreach (var dll in sourceDlls)
            {
                var src = Path.Combine(chosen, dll);
                if (File.Exists(src))
                {
                    var dest = Path.Combine(targetDir, dll);
                    File.Copy(src, dest, true);
                    copied.Add(dest);
                }
            }

            // Always write a probe json for whatever DLLs exist in targetDir
            var dllFiles = Directory.GetFiles(targetDir, "*.dll");
            var reports = new List<object>();
            foreach (var path in dllFiles)
            {
                try
                {
                    var bytes = File.ReadAllBytes(path);
                    var strings = ExtractPrintableStrings(bytes, 5)
                        .Where(s => s.IndexOf("Ipc", StringComparison.OrdinalIgnoreCase) >= 0
                                    || s.IndexOf("Quest", StringComparison.OrdinalIgnoreCase) >= 0
                                    || s.IndexOf("Start", StringComparison.OrdinalIgnoreCase) >= 0
                                    || s.IndexOf("Turn", StringComparison.OrdinalIgnoreCase) >= 0
                                    || s.IndexOf("InvokeFunc", StringComparison.OrdinalIgnoreCase) >= 0
                                    || s.IndexOf("InvokeAction", StringComparison.OrdinalIgnoreCase) >= 0)
                        .Distinct()
                        .ToArray();

                    reports.Add(new { Path = path, CandidateStrings = strings });
                }
                catch { }
            }

            var outPath = Path.Combine(targetDir, "questionable_probe.json");
            try
            {
                var json = JsonSerializer.Serialize(reports, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(outPath, json);
                return outPath;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static IEnumerable<string> ExtractPrintableStrings(byte[] data, int minLen)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < data.Length; i++)
            {
                var b = data[i];
                if (b >= 32 && b <= 126)
                {
                    sb.Append((char)b);
                }
                else
                {
                    if (sb.Length >= minLen)
                    {
                        yield return sb.ToString();
                    }
                    sb.Clear();
                }
            }
            if (sb.Length >= minLen) yield return sb.ToString();
        }
    }
}
