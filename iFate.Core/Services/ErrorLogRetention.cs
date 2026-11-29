namespace iFate.Services;

public static class ErrorLogRetention
{
    public static void Prune(string directory, string active, DateTime now, long maximumBytes = 128L * 1024 * 1024,
        int maximumFiles = 8, int maximumDays = 14, Action<Exception>? onFailure = null)
    {
        var files = new DirectoryInfo(directory).EnumerateFiles("ifate-errors-*.jsonl")
            .Where(f => !string.Equals(f.FullName, Path.GetFullPath(active), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => f.LastWriteTimeUtc).ThenBy(f => f.Name, StringComparer.Ordinal).ToArray();
        // Reserve one full active part so rotation cannot exceed the aggregate budget.
        long retained = 32L * 1024 * 1024;
        var count = 1;
        foreach (var file in files)
        {
            if (file.LastWriteTimeUtc < now.AddDays(-maximumDays) || count >= maximumFiles
                || file.Length > Math.Max(0, maximumBytes - retained))
            {
                try { file.Delete(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { onFailure?.Invoke(ex); }
            }
            else { retained += file.Length; ++count; }
        }
    }
}
