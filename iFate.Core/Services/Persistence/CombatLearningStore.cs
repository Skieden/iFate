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
                this.records = new List<FateLearningRecord>();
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
            return new List<FateLearningRecord>();
        }

        try
        {
            var json = File.ReadAllText(this.filePath);
            return JsonSerializer.Deserialize<List<FateLearningRecord>>(json, SerializerOptions) ?? new List<FateLearningRecord>();
        }
        catch
        {
            return new List<FateLearningRecord>();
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
