using System.Collections;
using System.Reflection;
using Dalamud.Plugin.Services;

namespace iFate.Services;

/// <summary>Standard BossMod transport independent of the shared BossMod.* IPC namespace.</summary>
internal sealed class StandardBossModCommandClient(ICommandManager commands)
{
    private static object? Read(object? value, string name) => value?.GetType().GetProperty(name)?.GetValue(value)
        ?? value?.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(value);
    private static IEnumerable<object> Items(object? value) => (value as IEnumerable)?.Cast<object>() ?? [];
    private object? Manager()
    {
        try
        {
            if (!commands.Commands.TryGetValue("/vbm", out var command)
                || command.Handler.Method.DeclaringType?.Assembly.GetName().Name != "BossMod") return null;
            var root = command.Handler.Target;
            var children = Read(root, "Subcommands") as IDictionary;
            var ar = children?["ar"];
            var set = (Read(ar, "Subcommands") as IDictionary)?["set"];
            var handler = Read(set, "ComplexHandler") as Delegate;
            var target = handler?.Target;
            if (target is null || target.GetType().Assembly.GetName().Name != "BossMod") return null;
            // Read the manager captured by the installed /vbm command; never mutate private provider state.
            var field = target.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(f => f.FieldType.FullName == "BossMod.Autorotation.RotationModuleManager");
            return field?.GetValue(target);
        }
        catch { return null; }
    }
    public bool Available => this.Manager() is not null;
    internal object? ObstacleManager()
    {
        try
        {
            if (!commands.Commands.TryGetValue("/vbm", out var command)
                || command.Handler.Method.DeclaringType?.Assembly.GetName().Name != "BossMod") return null;
            var children = Read(command.Handler.Target, "Subcommands") as IDictionary;
            var handler = Read(children?["clear-maps"], "SimpleHandler") as Delegate;
            var target = handler?.Target;
            if (target?.GetType().Assembly.GetName().Name != "BossMod") return null;
            return target.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(f => f.FieldType.FullName == "BossMod.Pathfinding.ObstacleMapManager")?.GetValue(target);
        }
        catch { return null; }
    }
    internal static Task? GenerationTask(object manager)
        => Read(manager, "_generationTask") as Task;
    public IReadOnlyList<string> PresetNames => Items(Read(Read(Read(this.Manager(), "Database"), "Presets"), "AllPresets"))
        .Select(p => Read(p, "Name")?.ToString()).OfType<string>().Where(n => n.Length > 0).Distinct().Order().ToArray();
    public bool GetActive(out string name)
    {
        var manager = this.Manager();
        var presets = Items(Read(manager, "Presets")).ToArray();
        name = presets.Length == 1 ? Read(presets[0], "Name")?.ToString() ?? "" : "";
        return manager is not null;
    }
    public bool SetActive(string name)
    {
        if (!this.Available || !this.PresetNames.Contains(name, StringComparer.Ordinal)
            || name.IndexOfAny(['\r', '\n', '\0']) >= 0) return false;
        if (!commands.ProcessCommand("/vbm ar set " + name)) return false;
        return this.GetActive(out var actual) && actual == name;
    }
    public bool ClearActive()
    {
        if (!this.Available || !commands.ProcessCommand("/vbm ar clear")) return false;
        return this.GetActive(out var actual) && actual.Length == 0;
    }
    public bool RotationActive(out bool active)
    {
        var manager = this.Manager();
        active = Items(Read(manager, "ActiveModulesFlat")).Any(m =>
            Read(m, "Module")?.GetType().Namespace is { } ns && ns != "BossMod.Autorotation.MiscAI");
        return manager is not null;
    }
    public bool ModuleName(out string name)
    {
        var manager = this.Manager();
        name = Read(Read(manager, "Bossmods"), "ActiveModule")?.GetType().Name ?? "";
        return manager is not null;
    }
    public string Describe()
    {
        this.GetActive(out var preset); this.RotationActive(out var active);
        return $"Standard BossMod /vbm: available={this.Available}, preset={preset}, rotationActive={active}; shared IPC bypassed";
    }
}
