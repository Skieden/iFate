using System.Text.Json;

namespace iFate.Services.Persistence;

internal sealed class CombatLearningStore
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

    public void Migrate(Configuration config)
    {
        ArgumentNullException.ThrowIfNull(config);
        this.Migrate(
            config.LearningDatabase,
            onMigrated: () =>
            {
                config.LearningDatabase.Clear();
                config.Save();
            });
    }

    internal void Migrate(List<FateLearningRecord> sourceRecords, Action? onMigrated = null)
    {
        ArgumentNullException.ThrowIfNull(sourceRecords);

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
                .Where(record => !string.IsNullOrWhiteSpace(record.FateKey))
                .ToList();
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

        try
        {
            var json = File.ReadAllText(this.filePath);
            return JsonSerializer.Deserialize<List<FateLearningRecord>>(json, SerializerOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private void Persist(List<FateLearningRecord> data)
    {
        try
        {
            var json = JsonSerializer.Serialize(data, SerializerOptions);
            File.WriteAllText(this.filePath, json);
        }
        catch
        {
        }
    }
}