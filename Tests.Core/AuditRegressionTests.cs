using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using iFate.Services;
using Xunit;

namespace iFate.Core.Tests;

public sealed class AuditRegressionTests
{
    [Fact]
    public void UnreachablePriorityTargetsCannotOverrideTheEligibleTargetSet()
    {
        var eligible = new HashSet<ulong> { 3, 4 };
        Assert.Equal(3ul, CombatPriorityPolicy.HighestEligibleTarget(eligible, 1, 2, 3, 4));
        Assert.Equal(4ul, CombatPriorityPolicy.HighestEligibleTarget(eligible, 1, 2, 4, 3));
        Assert.Equal(0ul, CombatPriorityPolicy.HighestEligibleTarget(eligible, 0, 1, 2));
    }

    [Theory]
    [InlineData(1187u, true)]
    [InlineData(1192u, true)]
    [InlineData(813u, false)]
    [InlineData(956u, false)]
    [InlineData(1186u, false)]
    public void RankScheduleUsesTerritoryIdentityInsteadOfTranslatedNames(uint zone, bool fourRanks)
        => Assert.Equal(fourRanks, FarmingCatalog.UsesFourSharedFateRanks(zone));

    [Fact]
    public void EncryptedJournalEncryptsNewEntriesAndMigratesExistingOnes()
    {
        if (!OperatingSystem.IsWindows()) return;
        var directory = Path.Combine(Path.GetTempPath(), "ifate-journal-audit-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "activity-journal.jsonl");
            File.WriteAllText(path, JsonSerializer.Serialize(new ActivityJournalEntry
            { TimestampUtc = DateTime.UtcNow, Action = "Existing private entry" }) + Environment.NewLine);
            using (var journal = new ActivityJournal(directory, encryptActivityJournal: true))
            {
                journal.MigrateToEncrypted();
                journal.Record(ActivityJournalOrigin.Manual, "Audit", "New private entry");
                journal.SetRetentionHours(12);
            }
            var lines = File.ReadAllLines(path);
            Assert.Equal(2, lines.Length);
            var decrypted = new List<string>();
            foreach (var line in lines)
                decrypted.Add(Encoding.UTF8.GetString(ProtectedData.Unprotect(
                    Convert.FromBase64String(line), null, DataProtectionScope.CurrentUser)));
            Assert.Contains(decrypted, json => json.Contains("Existing private entry"));
            Assert.Contains(decrypted, json => json.Contains("New private entry"));
            Assert.DoesNotContain("private entry", File.ReadAllText(path));
        }
        finally { Directory.Delete(directory, true); }
    }
}
