using System;
using System.Reflection;
using System.Reflection.Emit;
using iFate.Services;
using iFate.Services.Combat.Backends;
using Xunit;

namespace iFate.Tests.IpcMocks
{
    public class WrathComboIpcClientTests
    {
        [Fact]
        public void DynamicWrathComboApi_AllowsClientToInvokeMethods()
        {
            // Provide a minimal 'Dalamud' assembly so runtime type checks for
            // `IDalamudPluginInterface` succeed (match compiled version).
            var dalamudName = new AssemblyName("Dalamud") { Version = new Version(15, 0, 0, 5) };
            var dalamudAsm = AssemblyBuilder.DefineDynamicAssembly(dalamudName, AssemblyBuilderAccess.Run);
            var dalamudModule = dalamudAsm.DefineDynamicModule("dmdl");
            var idalamud = dalamudModule.DefineType("Dalamud.Plugin.IDalamudPluginInterface", TypeAttributes.Public | TypeAttributes.Interface | TypeAttributes.Abstract);
            var idalamudType = idalamud.CreateType();

            // No concrete implementation required for tests; leave the dynamic
            // interface type registered so reflection-based checks can succeed.

            // Build a lightweight dynamic assembly named "WrathCombo.API" with
            // the minimal types/methods WrathComboIpcClient expects.
            var asmName = new AssemblyName("WrathCombo.API");
            var asmBuilder = AssemblyBuilder.DefineDynamicAssembly(asmName, AssemblyBuilderAccess.Run);
            var module = asmBuilder.DefineDynamicModule("MainModule");

            // Wrapper type
            var wrapperBuilder = module.DefineType("WrathCombo.API.WrathIPCWrapper", TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Sealed | TypeAttributes.Abstract);

            // ErrorType enum (named with + so GetType lookup matches)
            var errorEnum = module.DefineEnum("WrathCombo.API.WrathIPCWrapper+ErrorType", TypeAttributes.Public, typeof(int));
            errorEnum.DefineLiteral("None", 0);
            var errorType = errorEnum.CreateType();

            // Config enum under namespace WrathCombo.API.Enum
            var configEnum = module.DefineEnum("WrathCombo.API.Enum.AutoRotationConfigOption", TypeAttributes.Public, typeof(int));
            configEnum.DefineLiteral("Option1", 0);
            var configType = configEnum.CreateType();

            // Init(ErrorType)
            var init = wrapperBuilder.DefineMethod("Init", MethodAttributes.Public | MethodAttributes.Static, typeof(void), new Type[] { errorType });
            var ilInit = init.GetILGenerator();
            ilInit.Emit(OpCodes.Ret);

            // IPCReady() -> bool
            var ipcReady = wrapperBuilder.DefineMethod("IPCReady", MethodAttributes.Public | MethodAttributes.Static, typeof(bool), Type.EmptyTypes);
            var ilIpcReady = ipcReady.GetILGenerator();
            ilIpcReady.Emit(OpCodes.Ldc_I4_1);
            ilIpcReady.Emit(OpCodes.Ret);

            // RegisterForLease(string,string) -> Guid
            var reg = wrapperBuilder.DefineMethod("RegisterForLease", MethodAttributes.Public | MethodAttributes.Static, typeof(Guid), new Type[] { typeof(string), typeof(string) });
            var ilReg = reg.GetILGenerator();
            ilReg.EmitCall(OpCodes.Call, typeof(Guid).GetMethod("NewGuid", BindingFlags.Public | BindingFlags.Static)!, null);
            ilReg.Emit(OpCodes.Ret);

            // ReleaseControl(Guid) -> object
            var release = wrapperBuilder.DefineMethod("ReleaseControl", MethodAttributes.Public | MethodAttributes.Static, typeof(object), new Type[] { typeof(Guid) });
            var ilRel = release.GetILGenerator();
            ilRel.Emit(OpCodes.Ldnull);
            ilRel.Emit(OpCodes.Ret);

            // GetAutoRotationState() -> bool
            var getAuto = wrapperBuilder.DefineMethod("GetAutoRotationState", MethodAttributes.Public | MethodAttributes.Static, typeof(bool), Type.EmptyTypes);
            var ilGetAuto = getAuto.GetILGenerator();
            ilGetAuto.Emit(OpCodes.Ldc_I4_1);
            ilGetAuto.Emit(OpCodes.Ret);

            // IsCurrentJobAutoRotationReady() -> bool
            var isReady = wrapperBuilder.DefineMethod("IsCurrentJobAutoRotationReady", MethodAttributes.Public | MethodAttributes.Static, typeof(bool), Type.EmptyTypes);
            var ilIsReady = isReady.GetILGenerator();
            ilIsReady.Emit(OpCodes.Ldc_I4_1);
            ilIsReady.Emit(OpCodes.Ret);

            // SetAutoRotationState(Guid,bool) -> string
            var setAuto = wrapperBuilder.DefineMethod("SetAutoRotationState", MethodAttributes.Public | MethodAttributes.Static, typeof(string), new Type[] { typeof(Guid), typeof(bool) });
            var ilSetAuto = setAuto.GetILGenerator();
            ilSetAuto.Emit(OpCodes.Ldstr, "Okay");
            ilSetAuto.Emit(OpCodes.Ret);

            // SetCurrentJobAutoRotationReady(Guid) -> string
            var setJob = wrapperBuilder.DefineMethod("SetCurrentJobAutoRotationReady", MethodAttributes.Public | MethodAttributes.Static, typeof(string), new Type[] { typeof(Guid) });
            var ilSetJob = setJob.GetILGenerator();
            ilSetJob.Emit(OpCodes.Ldstr, "Okay");
            ilSetJob.Emit(OpCodes.Ret);

            // SetAutoRotationConfigState(Guid, AutoRotationConfigOption, bool) -> string
            var setConfig = wrapperBuilder.DefineMethod("SetAutoRotationConfigState", MethodAttributes.Public | MethodAttributes.Static, typeof(string), new Type[] { typeof(Guid), configType, typeof(bool) });
            var ilSetConfig = setConfig.GetILGenerator();
            ilSetConfig.Emit(OpCodes.Ldstr, "Okay");
            ilSetConfig.Emit(OpCodes.Ret);

            // Create the wrapper type (assembly is now visible in AppDomain)
            var wrapperType = wrapperBuilder.CreateType();

            // Sanity checks for the emitted types
            Assert.NotNull(wrapperType);
            Assert.NotNull(configType);
            Assert.NotNull(errorType);
            Assert.NotNull(wrapperType.GetMethod("RegisterForLease", BindingFlags.Public | BindingFlags.Static));
            Assert.NotNull(wrapperType.GetMethod("IPCReady", BindingFlags.Public | BindingFlags.Static));

            // Provide a resolver to the client to bypass file-based discovery
            Func<object[]> resolver = () => new object[] { wrapperType!, configType!, errorType! };

            // Diagnostic: write loaded assemblies to temp log for debugging
            try
            {
                var log = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "iFate-wrath-test.log");
                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"Assemblies at {DateTime.UtcNow:o}:");
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    sb.AppendLine(a.FullName ?? "(null)");
                }
                System.IO.File.AppendAllText(log, sb.ToString());
            }
            catch { }

            // Create the client instance using the internal object+resolver constructor
            var clientInstance = new WrathComboIpcClient(null, () => new object?[] { wrapperType!, configType!, errorType! });
            Assert.True(clientInstance.IsAvailable()); // Cold call must resolve the method after initialization.

            // Do not populate the private pluginInterface field; EnsureLoaded
            // will prefer the Init(ErrorType) overload in test environments.

            // Ensure internal initialization succeeded before invoking methods
            var ensureLoadedMethod = typeof(WrathComboIpcClient).GetMethod("EnsureLoaded", BindingFlags.NonPublic | BindingFlags.Instance);
            var loadedObj = ensureLoadedMethod!.Invoke(clientInstance, Array.Empty<object>());
            var loaded = loadedObj is bool lb && lb;
            Assert.True(loaded, "EnsureLoaded failed");

            // Invoke TryRegisterForLease(out Guid)
            var regOk = clientInstance.TryRegisterForLease(out var lease);
            Assert.True(regOk);
            Assert.NotEqual(Guid.Empty, lease);

            // Invoke TryGetAutoRotationState(out bool)
            var getOk = clientInstance.TryGetAutoRotationState(out var enabled);
            Assert.True(getOk);
            Assert.True(enabled);

            // Invoke TryIsCurrentJobAutoRotationReady(out bool)
            var readyOk = clientInstance.TryIsCurrentJobAutoRotationReady(out var ready);
            Assert.True(readyOk);
            Assert.True(ready);

            // Invoke TrySetAutoRotationState(Guid,bool)
            var setOk = clientInstance.TrySetAutoRotationState(lease, true);
            Assert.True(setOk);

            // Invoke TrySetCurrentJobAutoRotationReady(Guid)
            var setJobOk = clientInstance.TrySetCurrentJobAutoRotationReady(lease);
            Assert.True(setJobOk);

            // Invoke TrySetConfigBool(Guid,string,bool)
            var setConfigOk = clientInstance.TrySetConfigBool(lease, "Option1", true);
            Assert.True(setConfigOk);
        }

        [Fact]
        public void CombatStartHandler_AppliesAllConfigOptions_WithoutShortCircuit()
        {
            var calls = new System.Collections.Generic.List<string>();
            var lease = Guid.NewGuid();

            var handler = new WrathComboCombatStartHandler(
                registerForLease: () => (true, lease),
                setConfigBool: (_, name, _) =>
                {
                    calls.Add(name);
                    // Simulate one config option failing
                    return name != "BypassFATE";
                },
                setAutoRotationState: (_, _) => true,
                getAutoRotationState: () => (true, true),
                setCurrentJobReady: _ => true,
                releaseControl: _ => true);

            var result = handler.TryStart(includeNpcs: true, onlyAttackInCombat: false);

            // All four required config options must be called even though "BypassFATE" fails
            Assert.Contains("FATEPriority", calls);
            Assert.Contains("BypassFATE", calls);
            Assert.Contains("IncludeNPCs", calls);
            Assert.Contains("OnlyAttackInCombat", calls);
            Assert.True(calls.Count >= 4);
            Assert.False(result.Started);
        }
    }
}
