using System.Text.Json.Serialization;

namespace SnowDownloader.Core.Models;

/// <summary>Registro de um vídeo já baixado (history.json). Mesmos campos do Go.</summary>
public sealed class HistoryEntry
{
    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("file")]
    public string File { get; set; } = string.Empty;

    /// <summary>Unix.</summary>
    [JsonPropertyName("when")]
    public long When { get; set; }
}
