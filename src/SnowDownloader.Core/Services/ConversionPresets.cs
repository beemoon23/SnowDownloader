using SnowDownloader.Core.Models;

namespace SnowDownloader.Core.Services;

/// <summary>
/// Presets de conversão e funções puras portados de convert.go.
/// </summary>
public static class ConversionPresets
{
    /// <summary>Filtro de vídeo que garante largura e altura pares (o H.264 exige isso).</summary>
    public const string EvenScale = "scale=trunc(iw/2)*2:trunc(ih/2)*2";

    public static readonly IReadOnlyList<ConversionFormat> Formats = new[]
    {
        new ConversionFormat
        {
            Name = "Vídeo — MP4 para WhatsApp (leve, até 720p)", Ext = "mp4", Tag = "whatsapp",
            Hint = "H.264 (perfil Main) + AAC, até 720p, otimizado para tocar no WhatsApp (celular e Web). Resolve o MP4 que \"não funciona\" no zap.",
            Args = new[]
            {
                "-map", "0:v:0", "-map", "0:a:0?",
                "-c:v", "libx264", "-preset", "medium", "-crf", "27", "-profile:v", "main", "-level", "4.0", "-pix_fmt", "yuv420p",
                "-vf", "scale='if(gt(iw,ih),min(1280,iw),min(720,iw))':-2," + EvenScale,
                "-c:a", "aac", "-b:a", "96k", "-ar", "44100", "-ac", "2",
                "-movflags", "+faststart",
            },
        },
        new ConversionFormat
        {
            Name = "Vídeo — MP4 compatível (H.264 + AAC)", Ext = "mp4",
            Hint = "Mantém a resolução original, recodifica para H.264 + AAC. Toca em praticamente qualquer aparelho.",
            Args = new[]
            {
                "-map", "0:v:0", "-map", "0:a:0?",
                "-c:v", "libx264", "-preset", "medium", "-crf", "20", "-pix_fmt", "yuv420p",
                "-vf", EvenScale,
                "-c:a", "aac", "-b:a", "192k",
                "-movflags", "+faststart",
            },
        },
        new ConversionFormat
        {
            Name = "Vídeo — MKV (só troca a caixa, sem perder qualidade)", Ext = "mkv",
            Hint = "Não recodifica: copia o vídeo e o áudio para dentro de um MKV. É rápido e não perde qualidade.",
            Args = new[] { "-map", "0:v?", "-map", "0:a?", "-c", "copy" },
        },
        new ConversionFormat
        {
            Name = "Vídeo — MOV (H.264 + AAC)", Ext = "mov",
            Hint = "H.264 + AAC dentro de um MOV (bom para editores de vídeo e aparelhos Apple).",
            Args = new[]
            {
                "-map", "0:v:0", "-map", "0:a:0?",
                "-c:v", "libx264", "-preset", "medium", "-crf", "20", "-pix_fmt", "yuv420p",
                "-vf", EvenScale,
                "-c:a", "aac", "-b:a", "192k",
            },
        },
        new ConversionFormat
        {
            Name = "Vídeo — WebM (VP9 + Opus)", Ext = "webm",
            Hint = "Formato aberto para web. A conversão é mais lenta que as outras.",
            Args = new[]
            {
                "-map", "0:v:0", "-map", "0:a:0?",
                "-c:v", "libvpx-vp9", "-crf", "32", "-b:v", "0", "-row-mt", "1", "-deadline", "good", "-cpu-used", "4", "-pix_fmt", "yuv420p",
                "-c:a", "libopus", "-b:a", "128k",
            },
        },
        new ConversionFormat
        {
            Name = "Vídeo — AVI (MPEG-4 + MP3)", Ext = "avi",
            Hint = "Formato antigo, para aparelhos e programas que só aceitam AVI.",
            Args = new[]
            {
                "-map", "0:v:0", "-map", "0:a:0?",
                "-c:v", "mpeg4", "-q:v", "4", "-pix_fmt", "yuv420p",
                "-c:a", "libmp3lame", "-q:a", "4",
            },
        },
        new ConversionFormat
        {
            Name = "Vídeo — GIF animado (480 px, até 20 s)", Ext = "gif", MaxSec = 20,
            Hint = "Pega os primeiros 20 segundos, 480 px de largura, sem áudio. GIF de vídeo longo fica gigante.",
            Args = new[]
            {
                "-t", "20", "-an",
                "-vf", "fps=12,scale=480:-1:flags=lanczos,split[s0][s1];[s0]palettegen[p];[s1][p]paletteuse",
                "-loop", "0",
            },
        },
        new ConversionFormat
        {
            Name = "Áudio — OPUS voz (WhatsApp, bem leve)", Ext = "opus", Tag = "voz",
            Hint = "OPUS mono de 32 kbps, o mesmo tipo das mensagens de voz do WhatsApp. Ótimo para fala, fraco para música.",
            Args = new[] { "-map", "0:a:0", "-vn", "-c:a", "libopus", "-b:a", "32k", "-ac", "1", "-ar", "48000", "-application", "voip" },
        },
        new ConversionFormat
        {
            Name = "Áudio — OPUS música (alta qualidade)", Ext = "opus",
            Hint = "OPUS de 128 kbps: som muito bom em pouco espaço.",
            Args = new[] { "-map", "0:a:0", "-vn", "-map_metadata", "0", "-c:a", "libopus", "-b:a", "128k", "-application", "audio" },
        },
        new ConversionFormat
        {
            Name = "Áudio — MP3", Ext = "mp3",
            Hint = "MP3 de qualidade alta (VBR ~190 kbps). Toca em qualquer lugar.",
            Args = new[] { "-map", "0:a:0", "-vn", "-map_metadata", "0", "-c:a", "libmp3lame", "-q:a", "2" },
        },
        new ConversionFormat
        {
            Name = "Áudio — M4A (AAC)", Ext = "m4a",
            Hint = "AAC de 192 kbps, o formato padrão de celulares e iTunes.",
            Args = new[] { "-map", "0:a:0", "-vn", "-map_metadata", "0", "-c:a", "aac", "-b:a", "192k" },
        },
        new ConversionFormat
        {
            Name = "Áudio — WAV (sem compressão)", Ext = "wav",
            Hint = "Som sem compressão. Arquivo grande, qualidade total.",
            Args = new[] { "-map", "0:a:0", "-vn", "-c:a", "pcm_s16le" },
        },
        new ConversionFormat
        {
            Name = "Áudio — FLAC (sem perdas)", Ext = "flac",
            Hint = "Compressão sem perda de qualidade, bem menor que o WAV.",
            Args = new[] { "-map", "0:a:0", "-vn", "-map_metadata", "0", "-c:a", "flac" },
        },
        new ConversionFormat
        {
            Name = "Áudio — OGG (Vorbis)", Ext = "ogg",
            Hint = "Vorbis de qualidade alta, formato aberto.",
            Args = new[] { "-map", "0:a:0", "-vn", "-map_metadata", "0", "-c:a", "libvorbis", "-q:a", "5" },
        },
    };

    public static IReadOnlyList<string> Names() => Formats.Select(f => f.Name).ToList();

    public static ConversionFormat Get(int index) =>
        index >= 0 && index < Formats.Count ? Formats[index] : Formats[0];

    /// <summary>Extensões aceitas quando uma PASTA é arrastada para o conversor.</summary>
    public static readonly IReadOnlySet<string> MediaExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".mov", ".avi", ".webm", ".flv", ".wmv", ".m4v", ".3gp", ".ts",
        ".mpg", ".mpeg", ".mp3", ".m4a", ".wav", ".flac", ".ogg", ".opus", ".aac", ".wma",
    };

    /// <summary>
    /// Transforma uma lista de caminhos em arquivos: arquivos soltos entram como
    /// estão; pastas entram com todos os vídeos/áudios que tiverem dentro.
    /// </summary>
    public static IReadOnlyList<string> ExpandPaths(IEnumerable<string> paths)
    {
        var result = new List<string>();
        foreach (var path in paths)
        {
            if (File.Exists(path))
            {
                result.Add(path);
            }
            else if (Directory.Exists(path))
            {
                foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                {
                    if (MediaExtensions.Contains(Path.GetExtension(file)))
                    {
                        result.Add(file);
                    }
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Escolhe um nome de saída que ainda não existe (o original nunca é sobrescrito).
    /// </summary>
    public static string UniqueOutputPath(string dir, string sourcePath, ConversionFormat format)
    {
        var baseName = Path.GetFileNameWithoutExtension(sourcePath);
        if (format.Tag.Length > 0)
        {
            baseName += " [" + format.Tag + "]";
        }

        var candidate = Path.Combine(dir, baseName + "." + format.Ext);
        for (var i = 1; i < 1000; i++)
        {
            if (!File.Exists(candidate))
            {
                return candidate;
            }

            candidate = Path.Combine(dir, $"{baseName} ({i}).{format.Ext}");
        }

        return candidate;
    }

    /// <summary>Monta a linha de comando completa do ffmpeg para uma conversão.</summary>
    public static IReadOnlyList<string> BuildArguments(string ffmpegSource, string outputPath, ConversionFormat format)
    {
        var args = new List<string> { "-hide_banner", "-nostdin", "-y", "-loglevel", "error", "-i", ffmpegSource };
        args.AddRange(format.Args);
        args.AddRange(new[] { "-progress", "pipe:1", "-nostats", outputPath });
        return args;
    }

    /// <summary>Transforma segundos em "1:05" ou "1:02:03".</summary>
    public static string FormatEta(double seconds)
    {
        if (seconds < 0)
        {
            seconds = 0;
        }

        var total = (int)Math.Round(seconds);
        var hours = total / 3600;
        var minutes = (total % 3600) / 60;
        var secs = total % 60;
        return hours > 0 ? $"{hours}:{minutes:D2}:{secs:D2}" : $"{minutes}:{secs:D2}";
    }

    /// <summary>Traduz os erros mais comuns do ffmpeg. Idêntico ao Go.</summary>
    public static string FriendlyConversionError(string message)
    {
        var lower = message.ToLowerInvariant();
        if (lower.Contains("matches no streams") || lower.Contains("does not contain any stream") ||
            lower.Contains("option 'map'"))
        {
            return "esse arquivo não tem áudio/vídeo para esse formato";
        }

        if (lower.Contains("invalid data found"))
        {
            return "arquivo corrompido ou não é um vídeo/áudio";
        }

        if (lower.Contains("unknown encoder") || lower.Contains("unrecognized option"))
        {
            return "o ffmpeg desta máquina não tem esse codec (apague a pasta tools para baixar de novo)";
        }

        if (lower.Contains("permission denied"))
        {
            return "sem permissão para gravar nessa pasta";
        }

        if (lower.Contains("no space left"))
        {
            return "sem espaço no disco";
        }

        // Pega a última linha não vazia.
        var lines = message.Trim().Split('\n');
        var last = lines.Length == 0 ? string.Empty : lines[^1].Trim();
        return last.Length == 0 ? "falha desconhecida" : YtDlpService.Shorten(last, 110);
    }
}
