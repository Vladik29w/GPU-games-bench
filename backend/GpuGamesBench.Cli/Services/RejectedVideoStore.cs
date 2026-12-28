using System.Text.Json;

namespace GpuGamesBench.Cli.Services;

public sealed class RejectedVideoEntry
{
    public string Reason { get; set; } = "";
    public DateTimeOffset RejectedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class RejectedVideoStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly string? _path;
    private readonly Dictionary<string, RejectedVideoEntry> _entries;

    private RejectedVideoStore(string? path, Dictionary<string, RejectedVideoEntry> entries)
    {
        _path = path;
        _entries = entries;
    }

    public int Count => _entries.Count;

    public static RejectedVideoStore Load(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return new RejectedVideoStore(null, new(StringComparer.Ordinal));
        }

        var fullPath = Path.GetFullPath(path.Trim());
        if (!File.Exists(fullPath))
        {
            return new RejectedVideoStore(fullPath, new(StringComparer.Ordinal));
        }

        try
        {
            var data = JsonSerializer.Deserialize<Dictionary<string, RejectedVideoEntry>>(
                File.ReadAllText(fullPath),
                JsonOptions);
            return new RejectedVideoStore(
                fullPath,
                data is null
                    ? new(StringComparer.Ordinal)
                    : new(data, StringComparer.Ordinal));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"  [warn] Failed to read rejected cache '{fullPath}': {ex.Message}. Starting fresh.");
            return new RejectedVideoStore(fullPath, new(StringComparer.Ordinal));
        }
    }

    public bool TryGet(string videoId, out RejectedVideoEntry? entry) =>
        _entries.TryGetValue(videoId, out entry);

    public void MarkRejected(string videoId, string reason)
    {
        _entries[videoId] = new RejectedVideoEntry
        {
            Reason = reason,
            RejectedAt = DateTimeOffset.UtcNow
        };
        Save();
    }

    public void Remove(string videoId)
    {
        if (_entries.Remove(videoId))
        {
            Save();
        }
    }

    private void Save()
    {
        if (_path is null) return;

        var dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllText(_path, JsonSerializer.Serialize(_entries, JsonOptions));
    }
}
