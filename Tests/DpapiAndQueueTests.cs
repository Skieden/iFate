using System;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Linq;
using Xunit;
using iFate.Services;

namespace iFate.Tests
{
    public class DpapiAndQueueTests : IDisposable
    {
        private readonly string tempDir;

        public DpapiAndQueueTests()
        {
            this.tempDir = Path.Combine(Path.GetTempPath(), "iFateTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(this.tempDir);
        }

        public void Dispose()
        {
            try { Directory.Delete(this.tempDir, recursive: true); } catch { }
        }

        // Use reflection to construct ActivityJournal and SightingsTelemetryService
        // so tests do not need compile-time Dalamud/Serilog references.

        [Fact]
        public void EncryptDecrypt_Roundtrip()
        {
            var json = "{\"hello\":\"world\"}";
            var svcType = typeof(SightingsTelemetryService);
            var encMethod = svcType.GetMethod("EncryptJson", BindingFlags.NonPublic | BindingFlags.Static);
            var decMethod = svcType.GetMethod("TryDecryptJson", BindingFlags.NonPublic | BindingFlags.Static);

            Assert.NotNull(encMethod);
            Assert.NotNull(decMethod);

            var encrypted = (string)encMethod.Invoke(null, new object[] { json })!;
            Assert.False(string.IsNullOrWhiteSpace(encrypted));

            var args = new object[] { encrypted, null! };
            var success = (bool)decMethod.Invoke(null, args)!;
            Assert.True(success);
            var decrypted = args[1] as string;
            Assert.Equal(json, decrypted);
        }

        [Fact]
        public void FileDecryptsWithTryDecryptJson()
        {
            var svcType = typeof(SightingsTelemetryService);
            var encMethod = svcType.GetMethod("EncryptJson", BindingFlags.NonPublic | BindingFlags.Static);
            var decMethod = svcType.GetMethod("TryDecryptJson", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(encMethod);
            Assert.NotNull(decMethod);

            var payload = new { TimestampUtc = DateTime.UtcNow, ClientId = "test-client", FateName = "UnitFate" };
            var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull });
            var encrypted = (string)encMethod.Invoke(null, new object[] { json })!;

            var filePath = Path.Combine(this.tempDir, Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(filePath, encrypted);

            var fileContents = File.ReadAllText(filePath);
            var args = new object[] { fileContents, null! };
            var ok = (bool)decMethod.Invoke(null, args)!;
            Assert.True(ok);
            var decrypted = args[1] as string;
            Assert.Equal(json, decrypted);
        }

        [Fact]
        public System.Threading.Tasks.Task FlushFailure_Requeues_WhenDalamudRuntimeAvailable()
        {
            // Integration test requires Dalamud runtime assembly resolution inside test host.
            var pluginLogInterface = TryResolveDalamudType("Dalamud.Plugin.Services.IPluginLog");
            return pluginLogInterface is null
                ? System.Threading.Tasks.Task.CompletedTask
                : this.FlushFailureRequeuesWithRuntimeAsync(pluginLogInterface);
        }

        private async System.Threading.Tasks.Task FlushFailureRequeuesWithRuntimeAsync(Type pluginLogInterface)
        {
            var svcType = typeof(SightingsTelemetryService);
            var payloadType = svcType.GetNestedType("SightingPayload", BindingFlags.Public);
            Assert.NotNull(payloadType);

            var config = new Configuration
            {
                EnableSightingsTelemetry = true,
                SightingsTelemetryEndpoint = string.Empty,
            };
            using var journal = new ActivityJournal(this.tempDir, pluginLog: null);
            var pluginLog = DispatchProxy.Create(pluginLogInterface, typeof(NullPluginLogProxy));

            var ctor = svcType.GetConstructors().First(c => c.GetParameters().Length == 3);
            var service = ctor.Invoke(new object?[] { config, pluginLog, journal });
            try
            {
                var payload = Activator.CreateInstance(payloadType!);
                Assert.NotNull(payload);
                payloadType!.GetProperty("ClientId")!.SetValue(payload, "test-client");
                payloadType.GetProperty("TimestampUtc")!.SetValue(payload, DateTime.UtcNow);
                payloadType.GetProperty("FateName")!.SetValue(payload, "Failure Injection Fate");
                payloadType.GetProperty("FateKey")!.SetValue(payload, "test:key");

                svcType.GetMethod("EnqueueSighting", BindingFlags.Public | BindingFlags.Instance)!
                    .Invoke(service, new[] { payload });
                var getQueueLength = svcType.GetMethod("GetQueueLength", BindingFlags.Public | BindingFlags.Instance)!;
                Assert.Equal(1, (int)getQueueLength.Invoke(service, null)!);

                var flushTask = (System.Threading.Tasks.Task)svcType
                    .GetMethod("TriggerFlushAsync", BindingFlags.Public | BindingFlags.Instance)!
                    .Invoke(service, null)!;
                await flushTask;

                Assert.Equal(1, (int)getQueueLength.Invoke(service, null)!);
            }
            finally
            {
                (service as IDisposable)?.Dispose();
            }
        }

        private static Type? TryResolveDalamudType(string typeName)
        {
            var existingType = Type.GetType($"{typeName}, Dalamud", throwOnError: false);
            if (existingType is not null)
            {
                return existingType;
            }

            var dalamudHome = Environment.GetEnvironmentVariable("DALAMUD_HOME");
            if (string.IsNullOrWhiteSpace(dalamudHome))
            {
                return null;
            }

            var dalamudPath = Path.Combine(dalamudHome, "Dalamud.dll");
            if (!File.Exists(dalamudPath))
            {
                return null;
            }

            var assembly = Assembly.LoadFrom(dalamudPath);
            return assembly.GetType(typeName, throwOnError: false);
        }

        private class NullPluginLogProxy : DispatchProxy
        {
            protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            {
                if (targetMethod?.ReturnType == typeof(void))
                {
                    return null;
                }

                if (targetMethod?.ReturnType.IsValueType == true)
                {
                    return Activator.CreateInstance(targetMethod.ReturnType);
                }

                return null;
            }
        }

    }
}
