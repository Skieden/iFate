using System.Text.Json;
using iFate;

namespace iFate.Services.Persistence;

public sealed class CombatLearningStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
    };

    private readonly string filePath;
    private readonly object syncRoot = new();
    private List<FateLearningRecord>? records;

    public CombatLearningStore(string configDirectory)
    {
        var directory = string.IsNullOrWhiteSpace(configDirectory)
            ? Environment.CurrentDirectory
            : configDirectory;
        Directory.CreateDirectory(directory);
        this.filePath = Path.Combine(directory, "combat_learning.json");
    }

    public List<FateLearningRecord> GetMutableRecords()
    {
        lock (this.syncRoot)
        {
            this.records ??= this.Load();
            return this.records;
        }
    }

    public int Count
    {
        get
        {
            lock (this.syncRoot)
            {
                this.records ??= this.Load();
                return this.records.Count;
            }
        }
    }

    public void Save()
    {
        lock (this.syncRoot)
        {
            this.records ??= this.Load();
            this.Persist(this.records);
        }
    }

    public void Migrate(List<FateLearningRecord> sourceRecords, Action? onMigrated = null)
    {
        if (sourceRecords is null) throw new ArgumentNullException(nameof(sourceRecords));

        lock (this.syncRoot)
        {
            if (File.Exists(this.filePath))
            {
                this.records = this.Load();
                return;
            }

            if (sourceRecords.Count == 0)
            {
                this.records = [];
                return;
            }

            this.records = sourceRecords
                .Where(record => record is not null && !string.IsNullOrWhiteSpace(record.FateKey))
                .ToList();
            Normalize(this.records);
            this.Persist(this.records);
            onMigrated?.Invoke();
        }
    }

    private List<FateLearningRecord> Load()
    {
        if (!File.Exists(this.filePath))
        {
            return [];
        }

        // A damaged or inaccessible store must not turn into an empty successful load:
        // the next save would otherwise destroy the only copy of learned encounters.
        var json = File.ReadAllText(this.filePath);
        var loaded = JsonSerializer.Deserialize<List<FateLearningRecord>>(json, SerializerOptions)
            ?? throw new InvalidDataException("Combat learning store contains null instead of a record list.");
        Normalize(loaded);
        return loaded;
    }

    private static void Normalize(List<FateLearningRecord> data)
    {
        data.RemoveAll(record => record is null);
        foreach (var record in data)
        {
            record.History ??= [];
            record.MobProfiles ??= [];
            record.History.RemoveAll(attempt => attempt is null);
            record.MobProfiles.RemoveAll(profile => profile is null);
        }
    }

    private void Persist(List<FateLearningRecord> data)
    {
        var json = JsonSerializer.Serialize(data, SerializerOptions);
        AtomicFile.WriteAllText(this.filePath, json);
    }
}
