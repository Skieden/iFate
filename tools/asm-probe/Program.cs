using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Collections.Generic;

internal static class AsmProbeProgram
{
    private static int Main(string[] args)
    {
        string baseDir = AppContext.BaseDirectory ?? Environment.CurrentDirectory;
        var repoRoot = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", ".."));
        var thirdPartyDir = Path.Combine(repoRoot, "third_party", "Questionable");

        var dlls = new List<string>();
        var providedArgs = args ?? Array.Empty<string>();
        if (providedArgs.Length > 0)
        {
            dlls.AddRange(providedArgs);
        }
        else
        {
            if (Directory.Exists(thirdPartyDir))
            {
                dlls.AddRange(Directory.GetFiles(thirdPartyDir, "*.dll"));
            }
        }

        if (dlls.Count == 0)
        {
            Console.Error.WriteLine("No DLLs found in third_party/Questionable and no paths provided.");
            return 1;
        }

        var report = new List<object>();

        foreach (var dll in dlls)
        {
            Console.WriteLine($"Probing: {dll}");
            Assembly? asm = null;
            var typeInfos = new List<object>();
            try
            {
                asm = Assembly.LoadFrom(dll);
                if (asm is not null)
                {
                    try
                    {
                        var types = asm.GetTypes().OrderBy(t => t.FullName).ToArray();
                        foreach (var t in types)
                        {
                            var methods = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                                .Select(m => new { Name = m.Name, IsStatic = m.IsStatic, Params = m.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name).ToArray() })
                                .ToArray();
                            var props = t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                                .Select(p => new { Name = p.Name, Type = p.PropertyType.Name }).ToArray();

                            if (methods.Length > 0 || props.Length > 0)
                            {
                                var typeName = t.FullName ?? t.Name;
                                typeInfos.Add(new { Type = typeName, Methods = methods, Properties = props });
                            }
                        }
                    }
                    catch (ReflectionTypeLoadException rtlex)
                    {
                        Console.Error.WriteLine($"Warning: partial type load for {dll}: {rtlex.Message}");
                        if (rtlex.LoaderExceptions != null)
                        {
                            foreach (var ex in rtlex.LoaderExceptions)
                            {
                                if (ex is null) continue;
                                Console.Error.WriteLine(ex.Message);
                            }
                        }
                        var typesArray = rtlex.Types;
                        Type[] loaded = typesArray is not null ? typesArray.Where(t => t is not null).Select(t => t!).ToArray() : Array.Empty<Type>();
                        foreach (var t in loaded)
                        {
                            if (t is null) continue;
                            var methods = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                                .Select(m => new { Name = m.Name, IsStatic = m.IsStatic, Params = m.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name).ToArray() })
                                .ToArray();
                            var props = t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                                .Select(p => new { Name = p.Name, Type = p.PropertyType.Name }).ToArray();

                            if (methods.Length > 0 || props.Length > 0)
                            {
                                typeInfos.Add(new { Type = t.FullName, Methods = methods, Properties = props });
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine($"Failed to enumerate types for {dll}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Warning: failed to load assembly {dll}: {ex.Message}");
            }

            // extract printable strings from the raw bytes regardless of reflection success
            try
            {
                var bytes = File.ReadAllBytes(dll);
                var strings = ExtractPrintableStrings(bytes, 5).Where(s => (s.Contains("Ipc", StringComparison.OrdinalIgnoreCase) || s.Contains("Quest", StringComparison.OrdinalIgnoreCase) || s.Contains("Start", StringComparison.OrdinalIgnoreCase) || s.Contains("Turn", StringComparison.OrdinalIgnoreCase) || s.Contains("InvokeFunc", StringComparison.OrdinalIgnoreCase) || s.Contains("InvokeAction", StringComparison.OrdinalIgnoreCase))).Distinct().ToArray();

                var dllReport = new {
                    Path = dll,
                    FullName = asm?.FullName,
                    ExportedTypes = typeInfos,
                    CandidateStrings = strings
                };

                report.Add(dllReport);

                var json = JsonSerializer.Serialize(dllReport, new JsonSerializerOptions { WriteIndented = true });
                var outName = Path.GetFileNameWithoutExtension(dll) + "_probe.json";
                var outPath = Path.Combine(Path.GetDirectoryName(dll) ?? ".", outName);
                File.WriteAllText(outPath, json);
                Console.WriteLine($"Wrote report: {outPath}");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Error extracting strings/writing report for {dll}: {ex.Message}");
            }
        }

        return 0;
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
