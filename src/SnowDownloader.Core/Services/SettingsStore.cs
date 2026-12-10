using System.Text.Json;
using SnowDownloader.Core.Models;

namespace SnowDownloader.Core.Services;

/// <summary>
/// settings.json em %APPDATA%\SnowDownloader — mesmo local e formato do Go,
/// para que usuários da versão Go mantenham suas configurações.
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;

    public SettingsStore(string? path = null)
    {
        _path = path ?? DefaultPath();
    }

    public static string DefaultPath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SnowDownloader", "settings.json");

    public AppSettings Load()
    {
        var settings = AppSettings.Default();
        try
        {
            if (!File.Exists(_path))
            {
                return settings;
            }

            var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path));
            if (loaded is null)
            {
                return settings;
            }

            settings = loaded;
            if (string.IsNullOrEmpty(settings.OutDir))
            {
                settings.OutDir = AppSettings.Default().OutDir;
            }
        }
        catch
        {
            // Arquivo corrompido: volta aos padrões, como o Go fazia (ignora o erro).
        }

        return settings;
    }

    public void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(settings, JsonOptions));
        }
        catch
        {
            // O Go também ignorava erros de gravação silenciosamente.
        }
    }
}
