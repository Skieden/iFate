using System;
using System.IO;
using System.Reflection;

internal static class RunUpdater
{
    private static int Main(string[] args)
    {
        var baseDir = AppContext.BaseDirectory ?? Environment.CurrentDirectory;
        string repoRoot = string.Empty;
        try
        {
            var dir = new DirectoryInfo(baseDir);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "iFate.sln")))
                {
                    repoRoot = dir.FullName;
                    break;
                }
                dir = dir.Parent;
            }
        }
        catch { }

        if (string.IsNullOrEmpty(repoRoot))
        {
            repoRoot = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", ".."));
        }

        var assemblyPath = Path.Combine(repoRoot, "artifacts", "plugin", "Release", "iFate.dll");
        if (!File.Exists(assemblyPath))
        {
            Console.Error.WriteLine($"Assembly not found: {assemblyPath}");
            return 2;
        }

        try
        {
            var asm = Assembly.LoadFrom(assemblyPath);
            var type = asm.GetType("iFate.Services.QuestionableUpdater", throwOnError: false, ignoreCase: false);
            if (type == null)
            {
                Console.Error.WriteLine("Type iFate.Services.QuestionableUpdater not found in assembly.");
                return 3;
            }

            // find a ctor that takes a string
            var ctor = type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(string) }, null);
            object? instance = null;
            if (ctor != null)
            {
                instance = ctor.Invoke(new object[] { repoRoot });
            }
            else
            {
                // try any ctor
                var ccs = type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (ccs.Length == 0)
                {
                    Console.Error.WriteLine("No constructors found for updater type.");
                    return 4;
                }
                // assume first accepts string or none
                var c = ccs[0];
                var ps = c.GetParameters();
                object[] pars = ps.Length == 1 ? new object[] { repoRoot } : Array.Empty<object>();
                instance = c.Invoke(pars);
            }

            if (instance == null)
            {
                Console.Error.WriteLine("Failed to create updater instance.");
                return 5;
            }

            var method = type.GetMethod("UpdateFromInstalledPlugin", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (method == null)
            {
                Console.Error.WriteLine("UpdateFromInstalledPlugin method not found.");
                return 6;
            }

            try
            {
                var result = method.Invoke(instance, null) as string;
                Console.WriteLine(result ?? string.Empty);
                return 0;
            }
            catch (TargetInvocationException tie) when (tie.InnerException is System.IO.IOException)
            {
                // fallback: attempt best-effort manual copy that skips locked files
                Console.Error.WriteLine("Updater threw IOException; performing best-effort fallback copy.");
                try
                {
                    var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    var basePath = Path.Combine(appData, "XIVLauncher", "installedPlugins", "Questionable");
                    if (Directory.Exists(basePath))
                    {
                        var dirs = Directory.GetDirectories(basePath).OrderByDescending(d => d).ToArray();
                        if (dirs.Length > 0)
                        {
                            var chosen = dirs[0];
                            var sourceDlls = new[] { "Questionable.dll", "WrathCombo.API.dll" };
                            var targetDir = Path.Combine(repoRoot, "third_party", "Questionable");
                            Directory.CreateDirectory(targetDir);
                            foreach (var dll in sourceDlls)
                            {
                                var src = Path.Combine(chosen, dll);
                                var dest = Path.Combine(targetDir, dll);
                                try
                                {
                                    if (File.Exists(src))
                                    {
                                        File.Copy(src, dest, true);
                                        Console.WriteLine($"Copied: {dest}");
                                    }
                                }
                                catch (Exception ex)
                                {
                                    Console.Error.WriteLine($"Skipping copy for {dll}: {ex.Message}");
                                }
                            }

                            // generate probe json like the updater
                            var reports = new System.Collections.Generic.List<object>();
                            var dllFiles = Directory.GetFiles(targetDir, "*.dll");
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
                                catch
                                {
                                }
                            }

                            var outPath = Path.Combine(targetDir, "questionable_probe.json");
                            var json = System.Text.Json.JsonSerializer.Serialize(reports, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                            File.WriteAllText(outPath, json);
                            Console.WriteLine(outPath);
                            return 0;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"Fallback failed: {ex}");
                    return 11;
                }

                Console.Error.WriteLine("No installed Questionable plugin found for fallback.");
                return 12;
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Exception invoking updater: {e}");
            if (e is TargetInvocationException tie && tie.InnerException != null)
            {
                Console.Error.WriteLine($"InnerException: {tie.InnerException}");
            }
            return 10;
        }
    }

    private static System.Collections.Generic.IEnumerable<string> ExtractPrintableStrings(byte[] data, int minLen)
    {
        var sb = new System.Text.StringBuilder();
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
