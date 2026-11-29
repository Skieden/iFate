using System;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using iFate.Services;
using Xunit;

namespace iFate.Tests
{
    public class ActivityJournalEncryptionTests : IDisposable
    {
        private readonly string tempDir;

        public ActivityJournalEncryptionTests()
        {
            this.tempDir = Path.Combine(Path.GetTempPath(), "iFate-ActivityJournalTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(this.tempDir);
        }

        public void Dispose()
        {
            try { Directory.Delete(this.tempDir, recursive: true); } catch { }
        }

        [Fact]
        public void RetentionAppliesEncryptionPolicyWithoutRequiringAnExpiredRecord()
        {
            var path = Path.Combine(this.tempDir, "activity-journal.jsonl");
            File.WriteAllText(path, JsonSerializer.Serialize(new ActivityJournalEntry
            { TimestampUtc = DateTime.UtcNow, Area = "Policy", Action = "Preserve me" }));
            using (var encrypted = new ActivityJournal(this.tempDir, encryptActivityJournal: true))
                encrypted.SetRetentionHours(1);
            var ciphertext = Assert.Single(File.ReadAllLines(path));
            Assert.False(ciphertext.StartsWith('{'));
            using (var plaintext = new ActivityJournal(this.tempDir, encryptActivityJournal: false))
                plaintext.SetRetentionHours(1);
            using var entry = JsonDocument.Parse(Assert.Single(File.ReadAllLines(path)));
            Assert.Equal("Preserve me", entry.RootElement.GetProperty("Action").GetString());
        }

        [Fact]
        public void RetentionDoesNotReencryptExistingProtectedRecords()
        {
            var path = Path.Combine(this.tempDir, "activity-journal.jsonl");
            File.WriteAllText(path, JsonSerializer.Serialize(new ActivityJournalEntry
            { TimestampUtc = DateTime.UtcNow, Action = "Keep ciphertext" }));
            using var journal = new ActivityJournal(this.tempDir, encryptActivityJournal: true);
            journal.SetRetentionHours(1);
            var original = File.ReadAllText(path);
            journal.SetRetentionHours(1);
            Assert.Equal(original, File.ReadAllText(path));
        }

        [Fact]
        public void MigratePlaintextToEncrypted_WritesDecryptableLines()
        {
            var opts = new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
            opts.Converters.Add(new JsonStringEnumConverter());

            var now = DateTime.UtcNow;
            var entries = new[]
            {
                new ActivityJournalEntry { Id = 1, Sequence = 1, TimestampUtc = now, Origin = ActivityJournalOrigin.Manual, Area = "T", Action = "A" },
                new ActivityJournalEntry { Id = 2, Sequence = 2, TimestampUtc = now, Origin = ActivityJournalOrigin.System, Area = "S", Action = "Start" }
            };

            var path = Path.Combine(this.tempDir, "activity-journal.jsonl");
            using (var w = new StreamWriter(path))
            {
                foreach (var e in entries)
                {
                    w.WriteLine(JsonSerializer.Serialize(e, opts));
                }
            }

            var ajType = typeof(ActivityJournal);

            // Simulate migration: encrypt each plaintext JSON line using ActivityJournal's private EncryptLine helper
            var encryptMethod = ajType.GetMethod("EncryptLine", BindingFlags.NonPublic | BindingFlags.Static);
            var tryDecrypt = ajType.GetMethod("TryDecryptLine", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(encryptMethod);
            Assert.NotNull(tryDecrypt);

            var originalLines = File.ReadAllLines(path);
            var encLines = new System.Collections.Generic.List<string>();
            foreach (var l in originalLines)
            {
                if (string.IsNullOrWhiteSpace(l)) continue;
                var enc = (string)encryptMethod.Invoke(null, new object[] { l })!;
                encLines.Add(enc);
            }

            File.WriteAllLines(path, encLines);

            var lines = File.ReadAllLines(path);
            Assert.NotEmpty(lines);

            foreach (var line in lines)
            {
                var args = new object[] { line, null! };
                var ok = (bool)tryDecrypt.Invoke(null, args)!;
                Assert.True(ok, "Line did not decrypt: " + line);
                var dec = args[1] as string;
                Assert.Contains("\"Area\":", dec);
            }
        }
    }
}
