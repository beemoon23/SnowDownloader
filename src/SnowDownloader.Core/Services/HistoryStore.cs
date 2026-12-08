using System.Text.Json;
using SnowDownloader.Core.Models;

namespace SnowDownloader.Core.Services;

/// <summary>
/// history.json em %APPDATA%\SnowDownloader — mesmo local e formato do Go.
/// Lembra o que já foi baixado, para avisar quando o mesmo link for colado de novo.
/// </summary>
public sealed class HistoryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly object _lock = new();
    private Dictionary<string, HistoryEntry> _entries = new(StringComparer.Ordinal);

    public HistoryStore(string? path = null)
    {
        _path = path ?? DefaultPath();
        Load();
    }

    public static string DefaultPath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SnowDownloader", "history.json");

    private void Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            var loaded = JsonSerializer.Deserialize<Dictionary<string, HistoryEntry>>(File.ReadAllText(_path));
            _entries = loaded ?? new Dictionary<string, HistoryEntry>(StringComparer.Ordinal);
        }
        catch
        {
            _entries = new Dictionary<string, HistoryEntry>(StringComparer.Ordinal);
        }
    }

    private void SaveLocked()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_entries, JsonOptions));
        }
        catch
        {
            // Mesmo comportamento do Go: ignora erros de gravação.
        }
    }

    public bool TryGet(string link, out HistoryEntry entry)
    {
        lock (_lock)
        {
            return _entries.TryGetValue(UrlHelper.NormalizeUrl(link), out entry!);
        }
    }

    public void Add(string link, string title, string file)
    {
        lock (_lock)
        {
            _entries[UrlHelper.NormalizeUrl(link)] = new HistoryEntry
            {
                Title = title,
                File = file,
                When = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            };
            SaveLocked();
        }
    }

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _entries.Count;
            }
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _entries = new Dictionary<string, HistoryEntry>(StringComparer.Ordinal);
            SaveLocked();
        }
    }
}
