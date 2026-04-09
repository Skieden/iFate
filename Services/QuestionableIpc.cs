using System.Reflection;
using Dalamud.Plugin;
using System;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using iFate.Content;

namespace iFate.Services
{
    internal sealed class QuestionableIpc : IQuestionableIpc, IDisposable
    {
        private readonly IDalamudPluginInterface pluginInterface = null!;
        private readonly string[] probePreferredNames;
        private readonly ActivityJournal? activityJournal;
        private readonly IpcPreferenceService ipcPreference;
        private readonly Timer? telemetryAggregationTimer;

        private static readonly string[] CandidateIpcNames = new[]
        {
            // Questionable-style IPCs discovered in the shipped plugin
            "IpcIsQuestAccepted",
            "IpcIsQuestComplete",
            "IpcStartQuest",
            "IpcStartSingleQuest",
            "IpcStartGathering",
            "IpcStartGatheringComplex",
            "IpcStop",
            "IpcIsRunning",
            "IpcGetCurrentQuestId",
            "IpcGetCurrentStepData",
            "IpcGetCurrentlyActiveEventQuests",
            "IpcAddQuestPriority",
            "IpcClearQuestPriority",
            "IpcExportQuestPriority",
            "IpcImportQuestPriority",
            "IpcInsertQuestPriority",
            "IpcRedoLookup",
            "IpcRedoLookupIndex",

            // common wrappers / alternative names
            "QuestionableIpc",
            "navmeshIpc",
            "NavmeshIpc",
            "bossModIpc",
            "notificationMasterIpc",
            "LifestreamIpc",
            "PandorasBoxIpc",
            "TextAdvanceIpc",
        };

        public QuestionableIpc(IDalamudPluginInterface pluginInterface, ActivityJournal? activityJournal = null)
        {
            this.pluginInterface = pluginInterface;
            this.probePreferredNames = LoadProbePreferredNames();
            this.activityJournal = activityJournal;
            try
            {
                var cfgDir = this.pluginInterface?.ConfigDirectory?.FullName ?? AppContext.BaseDirectory ?? Environment.CurrentDirectory;
                this.ipcPreference = new IpcPreferenceService(cfgDir);
            }
            catch
            {
                this.ipcPreference = new IpcPreferenceService(null);
            }
            try
            {
                // Start a background timer to aggregate telemetry periodically (every 5 minutes)
                this.telemetryAggregationTimer = new Timer(_ => { try { AggregateTelemetrySummary(); } catch { } }, null, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));
            }
            catch
            {
                // best-effort; if timer can't be created, continue without aggregation
            }
        }

        private void RecordIpcInvocation(string name, object[]? args, object? result, bool success)
        {
            try
            {
                if (this.activityJournal is null) return;
                string argsStr = "";
                try { if (args is not null && args.Length > 0) argsStr = System.Text.Json.JsonSerializer.Serialize(args); } catch { argsStr = "[args-serialize-failed]"; }
                string resStr = "";
                try { if (result is not null) resStr = System.Text.Json.JsonSerializer.Serialize(result); } catch { resStr = "[result-serialize-failed]"; }
                var detail = $"{name} args={argsStr} result={resStr} success={success}";
                this.activityJournal.Record(ActivityJournalOrigin.Automated, "Questionable", "InvokeIpc", detail);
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

        private string GetTelemetryDir()
        {
            try
            {
                var baseDir = AppContext.BaseDirectory ?? Environment.CurrentDirectory;
                var candidates = new[] {
                    Path.Combine(baseDir, "third_party", "Questionable"),
                    Path.Combine(baseDir, "..", "..", "..", "third_party", "Questionable"),
                    Path.Combine(Environment.CurrentDirectory, "third_party", "Questionable")
                };

                var dir = candidates.FirstOrDefault(Directory.Exists) ?? Path.Combine(baseDir, "third_party", "Questionable");
                Directory.CreateDirectory(dir);
                return dir;
            }
            catch
            {
                try
                {
                    var fallback = Path.Combine(Environment.CurrentDirectory, "third_party", "Questionable");
                    Directory.CreateDirectory(fallback);
                    return fallback;
                }
                catch
                {
                    return Environment.CurrentDirectory;
                }
            }
        }

        private void AppendTelemetryAndUpdateSummary(string name, object[]? args, object? result, bool success)
        {
            try
            {
                if (IsSyntheticIpcName(name)) return;
                var dir = GetTelemetryDir();
                var telemetryPath = Path.Combine(dir, "ipc_telemetry.jsonl");
                var entry = new
                {
                    TimestampUtc = DateTime.UtcNow,
                    Name = name,
                    Args = args,
                    Result = result,
                    Success = success
                };
                var jopts = new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
                var line = System.Text.Json.JsonSerializer.Serialize(entry, jopts);
                try
                {
                    File.AppendAllText(telemetryPath, line + Environment.NewLine);
                }
                catch { }
                // Appended telemetry; summary aggregation runs periodically in background timer
            }
            catch { }
        }

        private void AggregateTelemetrySummary()
        {
            try
            {
                var dir = GetTelemetryDir();
                var telemetryPath = Path.Combine(dir, "ipc_telemetry.jsonl");
                var summaryPath = Path.Combine(dir, "ipc_telemetry_summary.json");
                var lines = File.Exists(telemetryPath) ? File.ReadAllLines(telemetryPath) : Array.Empty<string>();
                var perName = new Dictionary<string, (int total, int success, Dictionary<string,int> argsCounts)> (StringComparer.OrdinalIgnoreCase);
                foreach (var l in lines)
                {
                    if (string.IsNullOrWhiteSpace(l)) continue;
                    try
                    {
                        var el = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(l);
                        if (!el.TryGetProperty("Name", out var nameEl)) continue;
                        var n = nameEl.GetString() ?? "";
                        if (IsSyntheticIpcName(n)) continue;
                        var succ = false;
                        if (el.TryGetProperty("Success", out var succEl) && succEl.ValueKind == System.Text.Json.JsonValueKind.True) succ = true;
                        string argsKey = "";
                        if (el.TryGetProperty("Args", out var argsEl) && argsEl.ValueKind != System.Text.Json.JsonValueKind.Null)
                        {
                            try { argsKey = argsEl.ToString() ?? ""; } catch { argsKey = "[args]"; }
                        }

                        if (!perName.TryGetValue(n, out var tuple)) tuple = (0, 0, new Dictionary<string,int>());
                        tuple.total++;
                        if (succ) tuple.success++;
                        if (!tuple.argsCounts.TryGetValue(argsKey, out var ac)) ac = 0;
                        tuple.argsCounts[argsKey] = ac + 1;
                        perName[n] = tuple;
                    }
                    catch { }
                }

                var summary = perName.Select(kv => new {
                    Name = kv.Key,
                    Total = kv.Value.total,
                    Success = kv.Value.success,
                    SuccessRate = kv.Value.total == 0 ? 0.0 : Math.Round(100.0 * kv.Value.success / kv.Value.total, 1),
                    TopArgs = kv.Value.argsCounts.OrderByDescending(a => a.Value).Take(5).Select(a => new { Args = a.Key, Count = a.Value })
                }).OrderByDescending(x => x.Total).ToArray();

                var opts = new JsonSerializerOptions { WriteIndented = true };
                try { File.WriteAllText(summaryPath, JsonSerializer.Serialize(summary, opts)); } catch { }
            }
            catch { }
        }

        public void Dispose()
        {
            try
            {
                this.telemetryAggregationTimer?.Dispose();
            }
            catch { }
        }

        private string[] LoadProbePreferredNames()
        {
            try
            {
                var baseDir = AppContext.BaseDirectory ?? Environment.CurrentDirectory;
                // try common locations relative to baseDir
                var candidates = new[] {
                    Path.Combine(baseDir, "third_party", "Questionable", "questionable_probe.json"),
                    Path.Combine(baseDir, "..", "..", "..", "third_party", "Questionable", "questionable_probe.json"),
                    Path.Combine(Environment.CurrentDirectory, "third_party", "Questionable", "questionable_probe.json")
                };

                string? probePath = candidates.FirstOrDefault(File.Exists);
                if (probePath is null) return Array.Empty<string>();

                var text = File.ReadAllText(probePath);
                var docs = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement[]>(text);
                if (docs is null) return Array.Empty<string>();

                // Build confidence scores by counting occurrences of candidate-like strings across docs
                var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var doc in docs)
                {
                    if (!doc.TryGetProperty("CandidateStrings", out var arr)) continue;
                    if (arr.ValueKind != System.Text.Json.JsonValueKind.Array) continue;
                    foreach (var item in arr.EnumerateArray())
                    {
                        if (item.ValueKind != System.Text.Json.JsonValueKind.String) continue;
                        var s = item.GetString();
                        if (string.IsNullOrEmpty(s)) continue;
                        if (!counts.TryGetValue(s, out var v)) v = 0;
                        counts[s] = v + 1;
                    }
                }

                // Normalize to a simple confidence score (0-100)
                var max = counts.Values.DefaultIfEmpty(1).Max();
                var scored = counts.Select(kv => new { Name = kv.Key, Score = (int)Math.Round(100.0 * kv.Value / max) }).OrderByDescending(x => x.Score).ThenBy(x => x.Name).ToArray();

                // Persist per-candidate scores next to probe
                try
                {
                    var dir = Path.GetDirectoryName(probePath) ?? Path.Combine(baseDir, "third_party", "Questionable");
                    var outPath = Path.Combine(dir, "ipc_priorities.json");
                    var json = System.Text.Json.JsonSerializer.Serialize(scored, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                    File.WriteAllText(outPath, json);
                }
                catch { }

                return scored.Select(x => x.Name).ToArray();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        public bool AnyIpcAvailable()
        {
            foreach (var name in CandidateIpcNames)
            {
                var sub = GetSubscriber(name);
                if (sub is not null) return true;
            }

            return false;
        }

        private object? GetSubscriber(string name)
        {
            try
            {
                return this.pluginInterface.GetIpcSubscriber<object>(name);
            }
            catch
            {
                return null;
            }
        }

        private bool HasInvoke(object subscriber)
        {
            if (subscriber is null) return false;
            var t = subscriber.GetType();
            var hasAction = t.GetProperty("HasAction");
            var hasFunction = t.GetProperty("HasFunction");
            if ((hasAction?.PropertyType == typeof(bool) && (bool)(hasAction.GetValue(subscriber) ?? false))
                || (hasFunction?.PropertyType == typeof(bool) && (bool)(hasFunction.GetValue(subscriber) ?? false)))
            {
                return true;
            }

            return false;
        }

        private bool TryInvoke(object subscriber, object[] args)
        {
            if (subscriber is null) return false;
            var t = subscriber.GetType();
            var invokeAction = t.GetMethod("InvokeAction");
            var invokeFunc = t.GetMethod("InvokeFunc");

            try
            {
                if (invokeAction is not null && invokeAction.GetParameters().Length == args.Length)
                {
                    invokeAction.Invoke(subscriber, args);
                    return true;
                }

                if (invokeFunc is not null)
                {
                    var pCount = invokeFunc.GetParameters().Length;
                    // Try calling as best-effort; if signature mismatches this will throw and be caught.
                    var result = invokeFunc.Invoke(subscriber, args.Length == 0 ? null : args);
                    return true;
                }
            }
            catch
            {
                return false;
            }

            return false;
        }

        private bool TryInvokeWithResult(object subscriber, object[] args, out object? result)
        {
            result = null;
            if (subscriber is null)
            {
                return false;
            }

            var t = subscriber.GetType();
            var invokeAction = t.GetMethod("InvokeAction");
            var invokeFunc = t.GetMethod("InvokeFunc");

            try
            {
                if (invokeFunc is not null)
                {
                    result = invokeFunc.Invoke(subscriber, args.Length == 0 ? null : args);
                    return true;
                }

                if (invokeAction is not null)
                {
                    invokeAction.Invoke(subscriber, args.Length == 0 ? null : args);
                    result = null;
                    return true;
                }
            }
            catch
            {
                result = null;
                return false;
            }

            return false;
        }

        public IEnumerable<string> ProbeAvailableIpcs()
        {
            foreach (var name in CandidateIpcNames)
            {
                var sub = GetSubscriber(name);
                if (sub is not null && HasInvoke(sub)) yield return name;
            }
        }

        public IEnumerable<QuestionableIpcInfo> ProbeAvailableIpcsDetailed()
        {
            foreach (var name in CandidateIpcNames)
            {
                var sub = GetSubscriber(name);
                if (sub is null)
                {
                    yield return new QuestionableIpcInfo(name, false, false);
                    continue;
                }

                var t = sub.GetType();
                var hasAction = false;
                var hasFunction = false;
                try
                {
                    var hasActionProp = t.GetProperty("HasAction");
                    var hasFuncProp = t.GetProperty("HasFunction");
                    if (hasActionProp?.PropertyType == typeof(bool))
                        hasAction = (bool)(hasActionProp.GetValue(sub) ?? false);
                    if (hasFuncProp?.PropertyType == typeof(bool))
                        hasFunction = (bool)(hasFuncProp.GetValue(sub) ?? false);
                }
                catch
                {
                    // best-effort only
                }

                yield return new QuestionableIpcInfo(name, hasAction, hasFunction);
            }
        }

        public bool RunFullAutoForBook(AnimusBookDefinition book)
        {
            if (book is null) return false;

            var successAny = false;
            foreach (var objective in book.Objectives.Where(o => o.Kind == AnimusObjectiveKind.Leve))
            {
                var argsVariants = new List<object[]>
                {
                    new object[] { book.BookKey, objective.ProgressKey },
                    new object[] { book.BookKey, objective.Title },
                    new object[] { objective.ProgressKey },
                    new object[] { objective.Title },
                    new object[] { book.BookKey },
                };

                var invoked = false;
                foreach (var candidate in CandidateIpcNames)
                {
                    var sub = GetSubscriber(candidate);
                    if (sub is null) continue;

                    foreach (var args in argsVariants)
                    {
                        if (TryInvoke(sub, args))
                        {
                            invoked = true;
                            successAny = true;
                            break;
                        }
                    }

                    if (invoked) break;
                }

                if (!invoked)
                {
                    // As a last resort try to call by leve title via any available IPC with a single string param
                    foreach (var name in CandidateIpcNames)
                    {
                        var sub = GetSubscriber(name);
                        if (sub is null) continue;
                        if (TryInvoke(sub, new object[] { objective.Title }))
                        {
                            invoked = true;
                            successAny = true;
                            break;
                        }
                    }
                }
            }

            return successAny;
        }

        private IEnumerable<object?> TryCallCandidates(params object[] args)
        {
            foreach (var name in CandidateIpcNames)
            {
                var sub = GetSubscriber(name);
                if (sub is null) continue;

                if (TryInvokeWithResult(sub, args, out var result))
                {
                    RecordIpcInvocation(name, args, result, true);
                    AppendTelemetryAndUpdateSummary(name, args, result, true);
                    yield return result;
                }
            }
        }

        public IpcResult<bool> IsQuestAccepted(int questId)
        {
            foreach (var name in new[] { "IpcIsQuestAccepted", "IpcIsQuestComplete", "IpcGetCurrentQuestId" })
            {
                var sub = GetSubscriber(name);
                if (sub is null) continue;

                if (TryInvokeWithResult(sub, new object[] { questId }, out var result))
                {
                    RecordIpcInvocation(name, new object[] { questId }, result, true);
                    if (result is bool b) return IpcResult<bool>.FromSuccess(b);
                    if (result is int i) return IpcResult<bool>.FromSuccess(i == questId);
                    if (result is string s && bool.TryParse(s, out var parsed)) return IpcResult<bool>.FromSuccess(parsed);
                    return IpcResult<bool>.FromSuccess(result is not null);
                }
            }

            return IpcResult<bool>.FromFailure("No suitable IPC found");
        }

        public IpcResult<bool> IsQuestComplete(int questId)
        {
            foreach (var name in new[] { "IpcIsQuestComplete", "IpcIsQuestAccepted" })
            {
                var sub = GetSubscriber(name);
                if (sub is null) continue;

                if (TryInvokeWithResult(sub, new object[] { questId }, out var result))
                {
                    RecordIpcInvocation(name, new object[] { questId }, result, true);
                    if (result is bool b) return IpcResult<bool>.FromSuccess(b);
                    if (result is string s && bool.TryParse(s, out var parsed)) return IpcResult<bool>.FromSuccess(parsed);
                    return IpcResult<bool>.FromSuccess(result is not null);
                }
            }

            return IpcResult<bool>.FromFailure("No suitable IPC found");
        }

        public IpcResult<bool> StartQuest(int questId)
        {
            foreach (var name in new[] { "IpcStartQuest", "IpcStartSingleQuest", "IpcStartGathering" })
            {
                var sub = GetSubscriber(name);
                if (sub is null) continue;

                    if (TryInvokeWithResult(sub, new object[] { questId }, out var result))
                    {
                        RecordIpcInvocation(name, new object[] { questId }, result, true);
                        AppendTelemetryAndUpdateSummary(name, new object[] { questId }, result, true);
                        if (result is bool b) return IpcResult<bool>.FromSuccess(b);
                        if (result is string s)
                        {
                            var ok = s.StartsWith("Okay", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "IGNORED", StringComparison.OrdinalIgnoreCase);
                            return IpcResult<bool>.FromSuccess(ok);
                        }

                        return IpcResult<bool>.FromSuccess(result is not null);
                    }
            }

            return IpcResult<bool>.FromFailure("No suitable IPC found to start quest");
        }

        public IpcResult<int?> GetCurrentQuestId()
        {
            foreach (var name in new[] { "IpcGetCurrentQuestId", "IpcGetCurrentlyActiveEventQuests" })
            {
                var sub = GetSubscriber(name);
                if (sub is null) continue;

                if (TryInvokeWithResult(sub, Array.Empty<object>(), out var result))
                {
                    RecordIpcInvocation(name, Array.Empty<object>(), result, true);
                    if (result is int i) return IpcResult<int?>.FromSuccess(i);
                    if (int.TryParse(result?.ToString() ?? string.Empty, out var parsed)) return IpcResult<int?>.FromSuccess(parsed);
                }
            }

            return IpcResult<int?>.FromFailure("No suitable IPC found for current quest id");
        }

        public IpcResult<object?> GetCurrentStepData(int questId)
        {
            foreach (var name in new[] { "IpcGetCurrentStepData", "IpcGetCurrentQuestId" })
            {
                var sub = GetSubscriber(name);
                if (sub is null) continue;

                if (TryInvokeWithResult(sub, new object[] { questId }, out var result))
                {
                    RecordIpcInvocation(name, new object[] { questId }, result, true);
                    return IpcResult<object?>.FromSuccess(result);
                }
            }

            return IpcResult<object?>.FromFailure("No suitable IPC found for step data");
        }

        public IpcResult<bool> IsRunning()
        {
            var sub = GetSubscriber("IpcIsRunning");
            if (sub is null) return IpcResult<bool>.FromFailure("IpcIsRunning not found");

            if (TryInvokeWithResult(sub, Array.Empty<object>(), out var result) && result is bool b)
            {
                RecordIpcInvocation("IpcIsRunning", Array.Empty<object>(), result, true);
                return IpcResult<bool>.FromSuccess(b);
            }

            return IpcResult<bool>.FromFailure("IpcIsRunning returned no usable result");
        }

        public IpcResult<bool> Stop()
        {
            var sub = GetSubscriber("IpcStop");
            if (sub is null) return IpcResult<bool>.FromFailure("IpcStop not found");

            if (TryInvokeWithResult(sub, Array.Empty<object>(), out var _res)) { RecordIpcInvocation("IpcStop", Array.Empty<object>(), _res, true); return IpcResult<bool>.FromSuccess(true); }
            return IpcResult<bool>.FromFailure("IpcStop invocation failed");
        }

        public IpcResult<bool> StartGathering(int gatherId)
        {
            var names = new[] { "IpcStartGathering", "IpcStartGatheringComplex" };
            foreach (var name in names)
            {
                var sub = GetSubscriber(name);
                if (sub is null) continue;

                if (TryInvokeWithResult(sub, new object[] { gatherId }, out var result))
                {
                    RecordIpcInvocation(name, new object[] { gatherId }, result, true);
                    if (result is bool b) return IpcResult<bool>.FromSuccess(b);
                    return IpcResult<bool>.FromSuccess(result is not null);
                }
            }

            return IpcResult<bool>.FromFailure("No suitable gathering IPC found");
        }

        public IpcResult<bool> AddQuestPriority(int questId)
        {
            var sub = GetSubscriber("IpcAddQuestPriority");
            if (sub is null) return IpcResult<bool>.FromFailure("IpcAddQuestPriority not found");

            if (TryInvokeWithResult(sub, new object[] { questId }, out var result)) { RecordIpcInvocation("IpcAddQuestPriority", new object[] { questId }, result, true); return IpcResult<bool>.FromSuccess(true); }
            return IpcResult<bool>.FromFailure("IpcAddQuestPriority invocation failed");
        }

        public IpcResult<bool> AcceptQuest(int questId)
        {
            // Prioritise explicit "start" IPCs discovered in the probe
            var candidates = new[] { "IpcStartSingleQuest", "IpcStartQuest", "StartSingleStep", "QuestionableIpc" };

            var candidateList = this.ipcPreference.GetPreferredNames(this.probePreferredNames.Length > 0 ? this.probePreferredNames : candidates);
            foreach (var name in candidateList)
            {
                var sub = GetSubscriber(name);
                if (sub is null) continue;

                // Common shapes: (int questId), (string questTitle), (int questId, bool)
                var attempts = new List<object[]>
                {
                    new object[] { questId },
                    new object[] { questId, true },
                    new object[] { questId.ToString() }
                };

                foreach (var args in attempts)
                {
                    if (TryInvokeWithResult(sub, args, out var result))
                    {
                        RecordIpcInvocation(name, args, result, true);
                        AppendTelemetryAndUpdateSummary(name, args, result, true);
                        if (result is bool b) return IpcResult<bool>.FromSuccess(b);
                        if (result is string s)
                        {
                            var ok = s.StartsWith("Okay", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "IGNORED", StringComparison.OrdinalIgnoreCase);
                            return IpcResult<bool>.FromSuccess(ok);
                        }

                        return IpcResult<bool>.FromSuccess(result is not null);
                    }
                }
            }

            // fallback: try any IPC with single string argument (title-based accept)
            foreach (var name in CandidateIpcNames)
            {
                var sub = GetSubscriber(name);
                if (sub is null) continue;
                    if (TryInvokeWithResult(sub, new object[] { questId.ToString() }, out var res))
                    {
                        RecordIpcInvocation(name, new object[] { questId.ToString() }, res, true);
                        AppendTelemetryAndUpdateSummary(name, new object[] { questId.ToString() }, res, true);
                        return IpcResult<bool>.FromSuccess(res is not null);
                    }
            }

            return IpcResult<bool>.FromFailure("No suitable IPC found to accept quest");
        }

        public IpcResult<bool> HandInQuest(int questId)
        {
            // Probe suggests these names related to hand-in flows; prefer explicit handin toggles
            var candidates = new[] { "EnableRequestHandin", "EnableQuestComplete", "EnableRequestFill", "QuestionableIpc" };

            var candidateList = this.ipcPreference.GetPreferredNames(this.probePreferredNames.Length > 0 ? this.probePreferredNames : candidates);
            foreach (var name in candidateList)
            {
                var sub = GetSubscriber(name);
                if (sub is null) continue;

                // Try both no-arg toggles and explicit quest id forms
                var attempts = new List<object[]>
                {
                    Array.Empty<object>(),
                    new object[] { questId },
                    new object[] { questId.ToString() },
                    new object[] { "TurnIn", questId }
                };

                foreach (var args in attempts)
                {
                    if (TryInvokeWithResult(sub, args, out var result))
                    {
                        RecordIpcInvocation(name, args, result, true);
                        if (result is bool b) return IpcResult<bool>.FromSuccess(b);
                        if (result is string s)
                        {
                            var ok = s.StartsWith("Okay", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "IGNORED", StringComparison.OrdinalIgnoreCase);
                            return IpcResult<bool>.FromSuccess(ok);
                        }

                        return IpcResult<bool>.FromSuccess(result is not null);
                    }
                }
            }

            // final fallback: try any IPC name with 'TurnIn' or 'Handin' string
            foreach (var name in CandidateIpcNames)
            {
                var sub = GetSubscriber(name);
                if (sub is null) continue;
                if (TryInvokeWithResult(sub, new object[] { "TurnIn", questId }, out var r))
                {
                    RecordIpcInvocation(name, new object[] { "TurnIn", questId }, r, true);
                    return IpcResult<bool>.FromSuccess(true);
                }
                if (TryInvokeWithResult(sub, new object[] { "Handin", questId }, out var r2))
                {
                    RecordIpcInvocation(name, new object[] { "Handin", questId }, r2, true);
                    return IpcResult<bool>.FromSuccess(true);
                }
            }

            return IpcResult<bool>.FromFailure("No suitable IPC found to hand-in quest");
        }

            public string DumpProbeResultsToFile(string? fileName = null)
            {
                var results = ProbeAvailableIpcsDetailed().ToList();
                var opts = new JsonSerializerOptions { WriteIndented = true };
                var json = JsonSerializer.Serialize(results, opts);

                try
                {
                    string? configDir = null;
                    try
                    {
                        var mi = this.pluginInterface.GetType().GetMethod("GetPluginConfigDirectory");
                        if (mi is not null)
                        {
                            configDir = mi.Invoke(this.pluginInterface, null) as string;
                        }
                    }
                    catch
                    {
                        configDir = null;
                    }

                    if (string.IsNullOrEmpty(configDir)) configDir = Environment.CurrentDirectory;
                    if (!Directory.Exists(configDir)) Directory.CreateDirectory(configDir);
                    var outName = string.IsNullOrWhiteSpace(fileName) ? "questionable_ipc_probe.json" : fileName!;
                    var outPath = Path.Combine(configDir, outName);
                    File.WriteAllText(outPath, json);
                    return outPath;
                }
                catch
                {
                    // fallback: write to cwd
                    var outPath = Path.Combine(Environment.CurrentDirectory, fileName ?? "questionable_ipc_probe.json");
                    try { File.WriteAllText(outPath, json); return outPath; } catch { return string.Empty; }
                }
            }
    }
}
