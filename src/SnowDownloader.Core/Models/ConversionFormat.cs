namespace SnowDownloader.Core.Models;

/// <summary>Um formato/preset de saída do conversor. Mesmos dados do Go (convert.go).</summary>
public sealed class ConversionFormat
{
    public required string Name { get; init; }
    public required string Ext { get; init; }

    /// <summary>Argumentos de saída do ffmpeg (vêm depois do -i).</summary>
    public required string[] Args { get; init; }

    /// <summary>Sufixo no nome do arquivo, ex.: "whatsapp" -> "video [whatsapp].mp4".</summary>
    public string Tag { get; init; } = string.Empty;

    /// <summary>0 = sem limite; usado no GIF para ajustar a barra de progresso.</summary>
    public double MaxSec { get; init; }

    /// <summary>Explicação mostrada embaixo da lista.</summary>
    public required string Hint { get; init; }
}
