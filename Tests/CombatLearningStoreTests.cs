using System.Text.Json;
using iFate.Services.Persistence;
using Xunit;

namespace iFate.Tests;

public sealed class CombatLearningStoreTests
{
    [Fact]
    public void Migrate_CopiesSourceLearningDatabase_WhenStoreFileDoesNotExist()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "iFate-CombatLearningStoreTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            var sourceRecords = new List<FateLearningRecord>
            {
                new()
                {
                    FateKey = "130|fate-a",
                    FateName = "FATE-A",
                    TerritoryTypeRowId = 130u,
                    CombatSampleCount = 3,
                },
            };

            var migrated = false;
            var store = new CombatLearningStore(tempRoot);
            store.Migrate(sourceRecords, onMigrated: () =>
            {
                sourceRecords.Clear();
                migrated = true;
            });

            Assert.True(migrated);
            Assert.Empty(sourceRecords);
            Assert.Equal(1, store.Count);

            var filePath = Path.Combine(tempRoot, "combat_learning.json");
            Assert.True(File.Exists(filePath));
            var payload = JsonSerializer.Deserialize<List<FateLearningRecord>>(File.ReadAllText(filePath));
            Assert.NotNull(payload);
            Assert.Single(payload!);
            Assert.Equal("130|fate-a", payload[0].FateKey);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void Migrate_UsesExistingStoreFile_AndLeavesSourceUntouched()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "iFate-CombatLearningStoreTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            var filePath = Path.Combine(tempRoot, "combat_learning.json");
            var existing = new List<FateLearningRecord>
            {
                new()
                {
                    FateKey = "131|fate-b",
                    FateName = "FATE-B",
                    TerritoryTypeRowId = 131u,
                },
            };
            File.WriteAllText(filePath, JsonSerializer.Serialize(existing));

            var sourceRecords = new List<FateLearningRecord>
            {
                new()
                {
                    FateKey = "130|fate-a",
                    FateName = "FATE-A",
                    TerritoryTypeRowId = 130u,
                },
            };

            var migrated = false;
            var store = new CombatLearningStore(tempRoot);
            store.Migrate(sourceRecords, onMigrated: () => migrated = true);

            Assert.False(migrated);
            Assert.Single(sourceRecords);
            Assert.Equal(1, store.Count);
            Assert.Equal("131|fate-b", store.GetMutableRecords()[0].FateKey);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }
}