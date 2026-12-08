using System.Text.Json.Serialization;

namespace SnowDownloader.Core.Models;

/// <summary>
/// O que o app lembra entre uma abertura e outra.
/// Os nomes JSON são idênticos aos do Go (<c>settings.json</c>), para que
/// usuários da versão Go mantenham suas configurações ao migrar.
/// </summary>
public sealed class AppSettings
{
    [JsonPropertyName("outDir")]
    public string OutDir { get; set; } = string.Empty;

    [JsonPropertyName("quality")]
    public int Quality { get; set; }

    [JsonPropertyName("cookies")]
    public int Cookies { get; set; }

    [JsonPropertyName("concurrency")]
    public int Concurrency { get; set; } = 1; // índice do combo => 2 downloads simultâneos

    [JsonPropertyName("thumbnail")]
    public bool Thumbnail { get; set; } = true;

    [JsonPropertyName("subtitles")]
    public bool Subtitles { get; set; }

    [JsonPropertyName("playlist")]
    public bool Playlist { get; set; }

    [JsonPropertyName("liveFromStart")]
    public bool LiveFromStart { get; set; }

    [JsonPropertyName("extraArgs")]
    public string ExtraArgs { get; set; } = string.Empty;

    /// <summary>Minimizar para a bandeja.</summary>
    [JsonPropertyName("trayMin")]
    public bool TrayMin { get; set; } = true;

    /// <summary>Unix da última atualização automática do yt-dlp.</summary>
    [JsonPropertyName("lastYtDlpCheck")]
    public long LastYtDlpCheck { get; set; }

    // Aba Converter
    [JsonPropertyName("convFormat")]
    public int ConvFormat { get; set; }

    [JsonPropertyName("convSameDir")]
    public bool ConvSameDir { get; set; } = true;

    [JsonPropertyName("convOutDir")]
    public string ConvOutDir { get; set; } = string.Empty;

    public static AppSettings Default()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new AppSettings
        {
            OutDir = Path.Combine(home, "Videos", "SnowDownloader"),
            Quality = 0,
            Cookies = 0,
            Concurrency = 1,
            Thumbnail = true,
            TrayMin = true,
            ConvFormat = 0, // MP4 para WhatsApp
            ConvSameDir = true,
        };
    }
}
