using System.Reflection;
using System.Reflection.Emit;
using iFate.Services;
using Xunit;

public sealed class RotationSolverModeTypeResolverTests
{
    [Theory]
    [InlineData("RotationSolver")]
    [InlineData("RotationSolver.Basic")]
    public void ResolvesModeFromBothMergedAndSplitReleases(string assemblyName)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(assemblyName), AssemblyBuilderAccess.RunAndCollect);
        var module = assembly.DefineDynamicModule("test");
        var mode = module.DefineEnum("RotationSolver.Basic.Data.StateCommandType", TypeAttributes.Public, typeof(byte));
        mode.DefineLiteral("Off", (byte)0); mode.DefineLiteral("Auto", (byte)1);
        var expected = mode.CreateTypeInfo()!.AsType();
        Assert.Same(expected, RotationSolverModeTypeResolver.Resolve([typeof(string).Assembly, assembly]));
        Assert.Equal((byte)1, Convert.ToByte(Enum.Parse(expected, "Auto")));
    }

    [Fact] public void ReturnsUnavailableWhenProviderAssemblyIsNotLoaded()
        => Assert.Null(RotationSolverModeTypeResolver.Resolve([typeof(string).Assembly]));

    [Fact] public void ResolvesInstalledEngineNamespace()
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("RotationSolver"), AssemblyBuilderAccess.RunAndCollect);
        var mode = assembly.DefineDynamicModule("test").DefineEnum("RotationSolver.Engine.Data.StateCommandType", TypeAttributes.Public, typeof(byte));
        mode.DefineLiteral("Off", (byte)0); mode.DefineLiteral("Auto", (byte)1); mode.DefineLiteral("Henched", (byte)5);
        var expected = mode.CreateTypeInfo()!.AsType();
        Assert.Same(expected, RotationSolverModeTypeResolver.Resolve([assembly]));
    }
}
