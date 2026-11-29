using System.Reflection;

namespace iFate.Services;

public static class RotationSolverModeTypeResolver
{
    public static Type? Resolve(IEnumerable<Assembly> assemblies)
    {
        // Current releases merge Basic into RotationSolver.dll; older releases ship it separately.
        foreach (var assembly in assemblies.Reverse().OrderByDescending(a => a.GetName().Name == "RotationSolver"))
        {
            Type? type;
            try { type = assembly.GetType("RotationSolver.Engine.Data.StateCommandType", throwOnError: false)
                    ?? assembly.GetType("RotationSolver.Basic.Data.StateCommandType", throwOnError: false); }
            catch { continue; }
            if (type is { IsEnum: true } && Enum.IsDefined(type, "Auto") && Enum.IsDefined(type, "Off")) return type;
        }
        return null;
    }
}
