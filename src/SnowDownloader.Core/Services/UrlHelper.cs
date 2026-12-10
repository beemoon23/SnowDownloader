using System.Globalization;
using System.Text.RegularExpressions;

namespace SnowDownloader.Core.Services;

/// <summary>
/// Funções puras portadas de section.go e history.go (Go): extração de URLs,
/// normalização de links e validação do trecho de vídeo.
/// </summary>
public static class UrlHelper
{
    private static readonly Regex UrlRegex = new(@"https?://[^\s""'<>]+", RegexOptions.Compiled);
    private static readonly Regex TimeRegex = new(@"^\d+(:\d{1,2}){0,2}(\.\d+)?$", RegexOptions.Compiled);

    /// <summary>Acha links no meio de qualquer texto (colado, .txt, atalho .url...), sem repetir.</summary>
    public static IReadOnlyList<string> ExtractUrls(string text)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>();
        foreach (Match m in UrlRegex.Matches(text))
        {
            var url = m.Value.TrimEnd('.', ',', ';', ')', ']', '}');
            if (url.Length == 0 || !seen.Add(url))
            {
                continue;
            }

            result.Add(url);
        }

        return result;
    }

    /// <summary>
    /// Deixa links "iguais" com a mesma forma (youtu.be/X e youtube.com/watch?v=X
    /// contam como o mesmo vídeo; # e / no fim não importam).
    /// </summary>
    public static string NormalizeUrl(string raw)
    {
        raw = raw.Trim();
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
        {
            return raw.TrimEnd('/');
        }

        var host = uri.Host.ToLowerInvariant();
        host = host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
        host = host.StartsWith("m.", StringComparison.Ordinal) ? host[2..] : host;

        switch (host)
        {
            case "youtu.be":
            {
                var id = uri.AbsolutePath.Trim('/');
                if (id.Length > 0)
                {
                    return "https://youtube.com/watch?v=" + id;
                }

                break;
            }

            case "youtube.com":
            {
                if (uri.AbsolutePath == "/watch")
                {
                    var v = GetQueryValue(uri.Query, "v");
                    if (!string.IsNullOrEmpty(v))
                    {
                        return "https://youtube.com/watch?v=" + v;
                    }
                }

                if (uri.AbsolutePath.StartsWith("/shorts/", StringComparison.Ordinal))
                {
                    var id = uri.AbsolutePath["/shorts/".Length..].Trim('/');
                    if (id.Length > 0)
                    {
                        return "https://youtube.com/watch?v=" + id;
                    }
                }

                break;
            }
        }

        var builder = new UriBuilder(uri)
        {
            Host = host,
            Scheme = uri.Scheme.ToLowerInvariant(),
            Fragment = string.Empty,
        };
        return builder.Uri.ToString().TrimEnd('/');
    }

    private static string? GetQueryValue(string query, string key)
    {
        if (string.IsNullOrEmpty(query))
        {
            return null;
        }

        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2 && parts[0] == key)
            {
                return Uri.UnescapeDataString(parts[1]);
            }
        }

        return null;
    }

    /// <summary>Converte "90", "1:30" ou "1:02:03" em segundos.</summary>
    public static double ToSeconds(string value)
    {
        double total = 0;
        foreach (var part in value.Split(':'))
        {
            _ = double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var v);
            total = (total * 60) + v;
        }

        return total;
    }

    /// <summary>
    /// Monta o valor de --download-sections ("*1:30-5:00"). Devolve "" quando o
    /// recurso está desligado. Lança <see cref="ArgumentException"/> com a mesma
    /// mensagem do Go quando o trecho é inválido.
    /// </summary>
    public static string BuildSectionArg(bool enabled, string from, string to)
    {
        if (!enabled)
        {
            return string.Empty;
        }

        from = from.Trim();
        to = to.Trim().ToLowerInvariant();
        if (from.Length == 0)
        {
            from = "0";
        }

        if (to.Length == 0 || to is "fim" or "end" or "inf")
        {
            to = "inf";
        }

        if (!TimeRegex.IsMatch(from))
        {
            throw new ArgumentException(
                $"O tempo inicial \"{from}\" não é válido.\n\nUse segundos (90) ou minutos:segundos (1:30) ou h:mm:ss (1:02:03).",
                nameof(from));
        }

        if (to != "inf")
        {
            if (!TimeRegex.IsMatch(to))
            {
                throw new ArgumentException(
                    $"O tempo final \"{to}\" não é válido.\n\nUse segundos (90), minutos:segundos (5:00), h:mm:ss, ou deixe vazio para ir até o fim.",
                    nameof(to));
            }

            if (ToSeconds(to) <= ToSeconds(from))
            {
                throw new ArgumentException("O tempo final precisa ser maior que o inicial.", nameof(to));
            }
        }

        return "*" + from + "-" + to;
    }
}
