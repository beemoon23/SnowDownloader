using SnowDownloader.Core.Models;

namespace SnowDownloader.Core.Services;

/// <summary>
/// Lógica pura do yt-dlp portada de engine.go: opções de qualidade, montagem
/// da linha de comando, leitura do progresso e tradução de erros.
/// </summary>
public static class YtDlpService
{
    public const string ProgressTemplate =
        "download:SNOW|%(progress._percent_str)s|%(progress._speed_str)s|%(progress._eta_str)s|%(info.title)s";

    public sealed record QualityOption(string Name, string Format, string Audio);

    /// <summary>Ordem aqui = ordem na tela. Idêntico ao Go.</summary>
    public static readonly IReadOnlyList<QualityOption> QualityOptions = new[]
    {
        new QualityOption("Melhor qualidade disponível (vídeo + áudio)", "bv*+ba/b", ""),
        new QualityOption("Até 2160p (4K)", "bv*[height<=2160]+ba/b[height<=2160]", ""),
        new QualityOption("Até 1440p", "bv*[height<=1440]+ba/b[height<=1440]", ""),
        new QualityOption("Até 1080p (Full HD)", "bv*[height<=1080]+ba/b[height<=1080]", ""),
        new QualityOption("Até 720p", "bv*[height<=720]+ba/b[height<=720]", ""),
        new QualityOption("Até 480p", "bv*[height<=480]+ba/b[height<=480]", ""),
        new QualityOption("Só áudio — MP3", "", "mp3"),
        new QualityOption("Só áudio — M4A", "", "m4a"),
        new QualityOption("Só áudio — melhor, formato original", "", "best"),
    };

    public static readonly IReadOnlyList<string> CookieBrowsers = new[]
    {
        "Nenhum", "chrome", "edge", "firefox", "brave", "opera", "vivaldi",
    };

    public static IReadOnlyList<string> QualityNames() =>
        QualityOptions.Select(q => q.Name).ToList();

    public static IReadOnlyList<string> CookieNames() =>
        CookieBrowsers
            .Select(c => c == "Nenhum" ? c : char.ToUpperInvariant(c[0]) + c[1..])
            .ToList();

    /// <summary>Monta a linha de comando do yt-dlp para um job. Idêntica à do Go.</summary>
    public static IReadOnlyList<string> BuildArguments(JobItem job, string toolsDir)
    {
        var o = job.Options;
        var args = new List<string>
        {
            "--newline",
            "--no-colors",
            "--encoding", "utf-8",
            "--ffmpeg-location", toolsDir,
            "--progress-template", ProgressTemplate,
            "-P", o.OutDir,
            "-o", "%(title).150B [%(id)s].%(ext)s",
            "--windows-filenames",
            "--no-mtime",
            "--retries", "10",
            "--fragment-retries", "10",
            // Baixa até 4 fragmentos em paralelo: vídeos do YouTube são
            // entregues em pedaços (DASH) e, em sequência, o download fica
            // muito lento mesmo com internet boa.
            "--concurrent-fragments", "4",
            // Se uma live for interrompida, o arquivo continua tocável.
            "--hls-use-mpegts",
        };

        var quality = QualityOptions[0];
        if (o.Quality >= 0 && o.Quality < QualityOptions.Count)
        {
            quality = QualityOptions[o.Quality];
        }

        if (quality.Audio.Length > 0)
        {
            args.AddRange(new[] { "-x", "--audio-format", quality.Audio, "--audio-quality", "0" });
        }
        else
        {
            // -S ordena por: maior resolução, depois prefere vídeo H.264 e áudio
            // AAC (m4a). Sem isso o YouTube entrega áudio Opus, que dentro de um
            // .mp4 fica mudo na maioria dos players do Windows.
            args.AddRange(new[]
            {
                "-f", quality.Format,
                "-S", "res,vcodec:h264,acodec:m4a",
                "--merge-output-format", "mp4",
            });
        }

        args.Add(o.Playlist ? "--yes-playlist" : "--no-playlist");
        if (o.Thumbnail)
        {
            args.AddRange(new[] { "--embed-thumbnail", "--embed-metadata" });
        }

        if (o.Subtitles && quality.Audio.Length == 0)
        {
            args.AddRange(new[] { "--write-subs", "--sub-langs", "pt.*,en.*", "--embed-subs" });
        }

        if (o.LiveFromStart)
        {
            args.Add("--live-from-start");
        }

        if (o.Section.Length > 0)
        {
            // Baixa só um trecho (ex.: "*1:30-5:00"; "inf" = até o fim).
            args.AddRange(new[] { "--download-sections", o.Section });
        }

        if (o.Cookies > 0 && o.Cookies < CookieBrowsers.Count)
        {
            args.AddRange(new[] { "--cookies-from-browser", CookieBrowsers[o.Cookies] });
        }

        if (!string.IsNullOrWhiteSpace(o.ExtraArgs))
        {
            args.AddRange(o.ExtraArgs.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }

        args.AddRange(new[] { "--", job.Url });
        return args;
    }

    /// <summary>
    /// Tenta achar o caminho do arquivo numa linha de saída do yt-dlp.
    /// Devolve "" quando a linha não fala de um arquivo de vídeo/áudio final.
    /// </summary>
    public static string PathFromLine(string line)
    {
        string? path = null;
        if (line.StartsWith("[Merger] Merging formats into ", StringComparison.Ordinal))
        {
            path = line["[Merger] Merging formats into ".Length..].Trim().Trim('"');
        }
        else if (line.StartsWith("[ExtractAudio] Destination: ", StringComparison.Ordinal))
        {
            path = line["[ExtractAudio] Destination: ".Length..];
        }
        else if (line.StartsWith("[VideoRemuxer] ", StringComparison.Ordinal) && line.Contains("Destination: ", StringComparison.Ordinal))
        {
            path = line[(line.IndexOf("Destination: ", StringComparison.Ordinal) + "Destination: ".Length)..];
        }
        else if (line.StartsWith("[download] Destination: ", StringComparison.Ordinal))
        {
            path = line["[download] Destination: ".Length..];
        }
        else if (line.StartsWith("[download] ", StringComparison.Ordinal) &&
                 line.EndsWith(" has already been downloaded", StringComparison.Ordinal))
        {
            path = line["[download] ".Length..];
            path = path[..^" has already been downloaded".Length];
        }

        path = (path ?? string.Empty).Trim();

        // Ignora legendas, miniaturas e arquivos temporários.
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            "" or ".vtt" or ".srt" or ".ass" or ".lrc" or ".json" or ".jpg" or ".jpeg"
                or ".png" or ".webp" or ".part" or ".ytdl" => string.Empty,
            _ => path,
        };
    }

    /// <summary>Corta um texto longo sem quebrar caracteres acentuados.</summary>
    public static string Shorten(string text, int maxLength)
    {
        if (text.Length <= maxLength)
        {
            return text;
        }

        return text[..maxLength] + "…";
    }

    public static string CleanValue(string value)
    {
        var trimmed = value.Trim();
        var lower = trimmed.ToLowerInvariant();
        return trimmed.Length == 0 || lower is "n/a" or "na" or "none" || lower.StartsWith("unknown", StringComparison.Ordinal)
            ? "—"
            : trimmed;
    }

    /// <summary>Traduz os erros mais comuns do yt-dlp. Idêntico ao Go.</summary>
    public static string FriendlyError(string message)
    {
        var lower = message.ToLowerInvariant();
        if (lower.Contains("sign in to confirm") || lower.Contains("not a bot"))
        {
            return "YouTube pediu login — escolha seu navegador em \"Cookies\"";
        }

        if (lower.Contains("login required") || lower.Contains("rate-limit") ||
            lower.Contains("requires authentication") || lower.Contains("private"))
        {
            return "Precisa de login — escolha seu navegador em \"Cookies\"";
        }

        if (lower.Contains("requested format is not available"))
        {
            return "Qualidade indisponível — tente \"Melhor qualidade\"";
        }

        if (lower.Contains("unsupported url"))
        {
            return "Link não suportado";
        }

        if (lower.Contains("video unavailable") || lower.Contains("has been removed"))
        {
            return "Vídeo indisponível";
        }

        if (lower.Contains("drm"))
        {
            return "Conteúdo com DRM — não dá para baixar";
        }

        if (lower.Contains("could not copy") && lower.Contains("cookie"))
        {
            return "Não consegui ler os cookies — feche o navegador e tente de novo";
        }

        var msg = message.Trim();
        if (msg.StartsWith("ERROR:", StringComparison.Ordinal))
        {
            msg = msg["ERROR:".Length..].Trim();
        }

        return msg.Length > 120 ? msg[..120] + "…" : msg;
    }

    /// <summary>
    /// Interpreta uma linha "SNOW|pct|speed|eta|title" do progresso.
    /// Devolve null quando a linha não é de progresso.
    /// O yt-dlp imprime o template como "[download] download:SNOW|..." — os
    /// prefixos "[download] " e "download:" são tolerados (o Go só aceitava
    /// linhas começando direto com "SNOW|", então o progresso podia não ser
    /// interpretado).
    /// </summary>
    public static ProgressUpdate? TryParseProgress(string line)
    {
        var normalized = line;
        if (normalized.StartsWith("[download] ", StringComparison.Ordinal))
        {
            normalized = normalized["[download] ".Length..];
        }

        if (normalized.StartsWith("download:", StringComparison.Ordinal))
        {
            normalized = normalized["download:".Length..];
        }

        if (!normalized.StartsWith("SNOW|", StringComparison.Ordinal))
        {
            return null;
        }

        var parts = normalized.Split('|', 5);
        if (parts.Length < 5)
        {
            return null;
        }

        var percent = CleanValue(parts[1]);
        double pctValue = -1;
        var numeric = parts[1].Trim().TrimEnd('%');
        if (double.TryParse(numeric, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var parsed))
        {
            pctValue = parsed;
        }

        var title = parts[4].Trim();
        return new ProgressUpdate(
            percent,
            pctValue,
            CleanValue(parts[2]),
            CleanValue(parts[3]),
            title.Length == 0 || title.Equals("NA", StringComparison.OrdinalIgnoreCase) ? null : title,
            percent == "—");
    }

    public sealed record ProgressUpdate(
        string Percent,
        double PctValue,
        string Speed,
        string Eta,
        string? Title,
        bool IsLive);
}
