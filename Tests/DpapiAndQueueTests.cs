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
    }
}
