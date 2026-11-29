using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace iFate.Services;

public sealed class TimelineEntry
{
    public int Line { get; init; }
    public double Time { get; init; }
    public string Name { get; init; } = "";
    public double Duration { get; set; }
    public double Before { get; set; } = 2.5;
    public double After { get; set; } = 2.5;
    public double? Jump { get; set; }
    public bool ForceJump { get; set; }
    public bool Hidden { get; set; }
    public string? LogType { get; set; }
    public Dictionary<string, Regex[]> Fields { get; } = [];
    public Regex? LegacySync { get; set; }
    public bool HasSync => this.LegacySync is not null || this.LogType is not null;
    public bool Matches(string[] fields, string raw, string? legacy)
    {
        try
        {
            if (this.LegacySync is not null) return this.LegacySync.IsMatch(legacy ?? raw);
            if (this.LogType is null || !TimelineLogSchema.Definitions.TryGetValue(this.LogType, out var definition)
                || fields.Length == 0 || fields[0] != definition.Type && !(this.LogType == "Ability" && fields[0] == "22")) return false;
            return this.Fields.All(pair => definition.Fields.TryGetValue(pair.Key, out var index) && index < fields.Length
                && pair.Value.Any(pattern => pattern.IsMatch(fields[index])));
        }
        catch (RegexMatchTimeoutException) { return false; }
    }
}
public sealed record CombatTimeline(IReadOnlyList<TimelineEntry> Entries);
public sealed record TimelineImport(CombatTimeline? Timeline, IReadOnlyList<string> Errors);

/// <summary>Data-only cactbot timeline grammar. No JavaScript, commands or trigger code is executed.</summary>
public static class CombatTimelineParser
{
    private static Regex Pattern(string value, bool anchored = false) => new(anchored ? "^(?:" + value + ")$" : value,
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(20));
    public static TimelineImport Parse(string text)
    {
        var errors = new List<string>(); var entries = new List<TimelineEntry>();
        var labels = new Dictionary<string, double>(StringComparer.Ordinal); var hidden = new HashSet<string>(StringComparer.Ordinal);
        var jumps = new List<(TimelineEntry Entry, string Destination)>();
        if (text.Length > 2_000_000) return new(null, ["Timeline exceeds 2 MB."]);
        var lines = text.Replace("\r", "").Split('\n');
        if (lines.Length > 20000) return new(null, ["Timeline exceeds 20,000 lines."]);
        for (var i = 0; i < lines.Length; i++)
        {
            try
            {
                var input = new Reader(lines[i]); if (input.End) continue;
                if (input.PeekWord("hideall")) { input.Word(); hidden.Add(input.Quoted()); input.RequireEnd(); continue; }
                var time = input.Number(true);
                if (input.PeekWord("label"))
                { input.Word(); var label = input.Quoted(); if (!labels.TryAdd(label, time)) throw new FormatException("Duplicate label: " + label); input.RequireEnd(); continue; }
                var entry = new TimelineEntry { Line = i + 1, Time = time, Name = input.Quoted() };
                var directives = new HashSet<string>();
                while (!input.End)
                {
                    var word = input.Word();
                    if (!directives.Add(word)) throw new FormatException("Duplicate directive: " + word);
                    switch (word)
                    {
                        case "duration": entry.Duration = input.Number(); break;
                        case "window":
                            entry.Before = input.Number();
                            if (input.Take(',')) entry.After = input.Number();
                            else entry.After = entry.Before /= 2;
                            break;
                        case "jump": case "forcejump":
                            if (jumps.Any(j => ReferenceEquals(j.Entry, entry))) throw new FormatException("jump and forcejump cannot be combined.");
                            jumps.Add((entry, input.Value())); entry.ForceJump = word == "forcejump"; break;
                        case "sync":
                            if (entry.HasSync) throw new FormatException("Multiple sync expressions.");
                            entry.LegacySync = Pattern(input.RegularExpression()); break;
                        default:
                            if (entry.HasSync) throw new FormatException("Multiple sync expressions.");
                            if (!TimelineLogSchema.Definitions.TryGetValue(word, out var definition)) throw new FormatException("Unsupported log type/directive: " + word);
                            entry.LogType = word;
                            foreach (var (field, values) in input.Fields())
                            {
                                if (!definition.Fields.ContainsKey(field)) throw new FormatException($"Unknown {word} field: {field}");
                                entry.Fields.Add(field, values.Select(value => Pattern(value, true)).ToArray());
                            }
                            break;
                    }
                }
                entries.Add(entry);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException)
            { if (errors.Count < 30) errors.Add($"Line {i + 1}: {ex.Message}"); }
        }
        foreach (var (entry, destination) in jumps)
        {
            if (labels.TryGetValue(destination, out var target)) entry.Jump = target;
            else if (double.TryParse(destination, NumberStyles.Float, CultureInfo.InvariantCulture, out target) && double.IsFinite(target) && target >= 0) entry.Jump = target;
            else errors.Add($"Line {entry.Line}: unknown jump label '{destination}'.");
        }
        foreach (var entry in entries) entry.Hidden = hidden.Contains(entry.Name);
        if (entries.Count == 0) errors.Add("No timeline entries found.");
        return errors.Count > 0 ? new(null, errors) : new(new(entries.OrderBy(e => e.Time).ThenBy(e => e.Line).ToArray()), errors);
    }
    private sealed class Reader(string text)
    {
        private int position;
        private void Space() { while (position < text.Length && char.IsWhiteSpace(text[position])) position++; }
        public bool End { get { Space(); return position >= text.Length || text[position] == '#'; } }
        public bool PeekWord(string word) { Space(); return text.AsSpan(position).StartsWith(word) && (position + word.Length == text.Length || char.IsWhiteSpace(text[position + word.Length])); }
        public bool Take(char c) { Space(); if (position >= text.Length || text[position] != c) return false; position++; return true; }
        private void Require(char c) { if (!Take(c)) throw new FormatException($"Expected '{c}'."); }
        public void RequireEnd() { if (!End) throw new FormatException("Unexpected trailing text."); }
        public string Word()
        {
            Space(); var start = position;
            while (position < text.Length && (char.IsLetterOrDigit(text[position]) || text[position] == '_')) position++;
            if (start == position) throw new FormatException("Expected a keyword.");
            return text[start..position];
        }
        public double Number(bool allowNegative = false)
        {
            Space(); var start = position;
            while (position < text.Length && (char.IsDigit(text[position]) || text[position] is '.' or '+' or '-' or 'e' or 'E')) position++;
            if (!double.TryParse(text[start..position], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value) || !allowNegative && value < 0 || value > 10000000 || value < -10000000)
                throw new FormatException("Expected a finite, nonnegative time/number.");
            return value;
        }
        public string Value()
        {
            Space(); if (position < text.Length && text[position] is '\'' or '"') return Quoted();
            return Number().ToString(CultureInfo.InvariantCulture);
        }
        public string Quoted()
        {
            Space(); if (position >= text.Length || text[position] is not ('\'' or '"')) throw new FormatException("Expected a quoted string.");
            var quote = text[position++]; var output = new StringBuilder();
            while (position < text.Length)
            {
                var c = text[position++]; if (c == quote) return output.ToString();
                if (c != '\\') { output.Append(c); continue; }
                if (position >= text.Length) break;
                c = text[position++];
                switch (c)
                {
                    case 'n': output.Append('\n'); break;
                    case 'r': output.Append('\r'); break;
                    case 't': output.Append('\t'); break;
                    case 'u':
                        if (position + 4 > text.Length) throw new FormatException("Invalid Unicode escape.");
                        output.Append((char)ushort.Parse(text.Substring(position, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); position += 4; break;
                    case '\\': case '\'': case '"': case '/': output.Append(c); break;
                    default: throw new FormatException("Invalid string escape. Regex backslashes must be doubled.");
                }
            }
            throw new FormatException("Unterminated string.");
        }
        public string RegularExpression()
        {
            Require('/'); var output = new StringBuilder(); var escaped = false;
            while (position < text.Length)
            {
                var c = text[position++]; if (c == '/' && !escaped) return output.ToString();
                output.Append(c); escaped = c == '\\' && !escaped;
            }
            throw new FormatException("Unterminated sync regex.");
        }
        public Dictionary<string, string[]> Fields()
        {
            Require('{'); var fields = new Dictionary<string, string[]>(StringComparer.Ordinal);
            while (!Take('}'))
            {
                Space(); var key = position < text.Length && text[position] is '\'' or '"' ? Quoted() : Word(); Require(':');
                var values = new List<string>();
                if (Take('['))
                {
                    while (!Take(']')) { values.Add(Quoted()); if (!Take(',')) { Require(']'); break; } }
                }
                else values.Add(Quoted());
                if (values.Count == 0 || !fields.TryAdd(key, values.ToArray())) throw new FormatException("Empty or duplicate sync field.");
                if (!Take(',')) { Require('}'); break; }
            }
            return fields;
        }
    }
}

public sealed class CombatTimelineClock(CombatTimeline timeline)
{
    private double anchorTime;
    private double anchorWall;
    private double processed;
    private double lastSyncWall = double.NegativeInfinity;
    private TimelineEntry? overhang;
    private double overhangUntil;
    public bool Running { get; private set; }
    public int Generation { get; private set; }
    public string LastSync { get; private set; } = "Waiting for a matching log event";
    public double Time(double wall) => Running ? anchorTime + Math.Max(0, wall - anchorWall) : 0;
    public void Reset() { Running = false; anchorTime = 0; processed = 0; overhang = null; lastSyncWall = double.NegativeInfinity; Generation++; LastSync = "Reset; waiting for a matching log event"; }
    public void Start(double wall) => Seek(0, wall, false, "Manual start");
    private void Seek(double destination, double wall, bool stop, string reason)
    {
        if (destination < Time(wall) - .1) Generation++;
        anchorTime = destination; anchorWall = wall; processed = destination; Running = !stop;
        LastSync = reason; overhang = null;
    }
    public bool Feed(string[] fields, string raw, string? legacy, double wall)
    {
        var current = Time(wall);
        foreach (var entry in timeline.Entries)
        {
            var inWindow = current >= entry.Time - entry.Before && current <= entry.Time + entry.After;
            var inOverhang = ReferenceEquals(entry, overhang) && wall <= overhangUntil;
            if (!entry.HasSync || !(inWindow || inOverhang) || !entry.Matches(fields, raw, legacy)) continue;
            // An action hitting multiple party members must not repeatedly take a loop jump.
            if (wall - lastSyncWall < .15 && entry.Jump != 0) return false;
            lastSyncWall = wall;
            Seek(entry.Jump ?? entry.Time, wall, entry.Jump == 0, $"{entry.Name} (line {entry.Line})");
            return true;
        }
        return false;
    }
    public void Advance(double wall)
    {
        if (!Running) return;
        for (var count = 0; count < 32; count++)
        {
            var current = Time(wall);
            var jump = timeline.Entries.FirstOrDefault(e => e.ForceJump && e.Jump.HasValue && e.Time > processed + .0001 && e.Time <= current);
            if (jump is null) { processed = current; return; }
            var overrun = current - jump.Time; var destination = jump.Jump!.Value;
            Seek(destination, wall - overrun, destination == 0, $"Forcejump at {jump.Time:0.0}");
            if (jump.After > 0) { overhang = jump; overhangUntil = wall - overrun + jump.After; }
            if (!Running) return;
        }
        Reset(); LastSync = "Timeline stopped: excessive forcejump loop";
    }
}
