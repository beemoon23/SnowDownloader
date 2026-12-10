using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SnowDownloader.Core.Services;

/// <summary>
/// Atualização automática do próprio app e do yt-dlp. Portado de update.go.
/// A versão vem do InformationalVersion do assembly (o CI preenche com o SHA
/// do commit); cópias compiladas localmente ficam com "dev" e não se atualizam.
/// </summary>
public sealed class UpdateService
{
    public const string UpdateApi = "https://api.github.com/repos/beemoon23/SnowDownloader/releases/tags/latest";
    public const string ExeAsset = "SnowDownloader.exe";

    private static readonly Regex BuildRegex = new(@"build:([0-9a-f]{7,40})", RegexOptions.Compiled);

    private readonly ToolManager _tools;

    public UpdateService(ToolManager tools)
    {
        _tools = tools;
    }

    /// <summary>Código da versão desta cópia ("dev" quando compilada fora do GitHub).</summary>
    public static string BuildId
    {
        get
        {
            var version = Assembly.GetEntryAssembly()
                ?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion ?? "dev";
            // O InformationalVersion pode vir como "1.0.0+abc1234"; pega o SHA.
            var plus = version.IndexOf('+');
            if (plus >= 0)
            {
                version = version[(plus + 1)..];
            }

            return string.IsNullOrWhiteSpace(version) ? "dev" : version;
        }
    }

    public static string VersionSuffix() => BuildId == "dev" ? string.Empty : " " + BuildId;

    public static bool SameBuild(string a, string b) =>
        a.Length > 0 && b.Length > 0 && (a.StartsWith(b, StringComparison.Ordinal) || b.StartsWith(a, StringComparison.Ordinal));

    /// <summary>
    /// IsWinUi indica se a release "latest" é da versão WinUI (C#).
    /// Hoje ela ainda é a versão antiga em Go: sem esse marcador, qualquer
    /// SHA diferente era tratado como "versão nova" e o app C# se
    /// "atualizava" para o .exe velho em Go. Até existir um canal de
    /// release WinUI (corpo com "winui:SHA"), a auto-atualização fica
    /// desligada — ver MainViewModel.CheckAppUpdateAsync.
    /// </summary>
    public sealed record RemoteInfo(string Build, string Url, bool IsWinUi);

    private sealed class ReleaseDto
    {
        [JsonPropertyName("body")]
        public string Body { get; set; } = string.Empty;

        [JsonPropertyName("assets")]
        public List<AssetDto> Assets { get; set; } = new();
    }

    private sealed class AssetDto
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("browser_download_url")]
        public string Url { get; set; } = string.Empty;
    }

    /// <summary>Lê a release "latest" do GitHub e devolve o build e o link do .exe.</summary>
    public static async Task<RemoteInfo> FetchRemoteAsync(CancellationToken cancellationToken = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        using var request = new HttpRequestMessage(HttpMethod.Get, UpdateApi);
        request.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        request.Headers.TryAddWithoutValidation("User-Agent", "SnowDownloader");

        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"o GitHub respondeu {response.StatusCode}");
        }

        var release = JsonSerializer.Deserialize<ReleaseDto>(await response.Content.ReadAsStringAsync(cancellationToken))
            ?? throw new InvalidOperationException("a release publicada não tem o formato esperado");

        var build = string.Empty;
        var match = BuildRegex.Match(release.Body);
        if (match.Success)
        {
            build = match.Groups[1].Value;
        }

        var url = release.Assets
            .FirstOrDefault(a => a.Name.Equals(ExeAsset, StringComparison.OrdinalIgnoreCase))?.Url ?? string.Empty;

        if (build.Length == 0 || url.Length == 0)
        {
            throw new InvalidOperationException("a release publicada não tem o formato esperado");
        }

        var isWinUi = release.Body.Contains("winui", StringComparison.OrdinalIgnoreCase);
        return new RemoteInfo(build, url, isWinUi);
    }

    /// <summary>Baixa o .exe novo e troca pelo atual. Devolve o caminho do .exe para reabrir.</summary>
    public async Task<string> SwapExeAsync(
        string url,
        Action<long, long>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("não consegui localizar o .exe atual");
        var newPath = exe + ".new";
        var oldPath = exe + ".old";

        await ToolManager.DownloadFileAsync(url, newPath, onProgress, cancellationToken);

        // Confere se é mesmo um programa do Windows (começa com "MZ") e tem tamanho razoável.
        var info = new FileInfo(newPath);
        if (!info.Exists || info.Length < 1 << 20)
        {
            TryDelete(newPath);
            throw new InvalidOperationException("o arquivo baixado veio incompleto");
        }

        await using (var stream = File.OpenRead(newPath))
        {
            var head = new byte[2];
            _ = await stream.ReadAsync(head, cancellationToken);
            if (head[0] != (byte)'M' || head[1] != (byte)'Z')
            {
                TryDelete(newPath);
                throw new InvalidOperationException("o arquivo baixado não é um programa válido");
            }
        }

        TryDelete(oldPath);
        try
        {
            File.Move(exe, oldPath);
        }
        catch (Exception ex)
        {
            TryDelete(newPath);
            throw new InvalidOperationException(
                $"não consegui trocar o programa ({ex.Message}).\n\nSe ele está em \"Arquivos de Programas\", reinstale pelo Setup mais recente", ex);
        }

        try
        {
            File.Move(newPath, exe);
        }
        catch
        {
            TryMove(oldPath, exe); // volta o antigo
            throw;
        }

        return exe;
    }

    /// <summary>Apaga restos de atualizações anteriores.</summary>
    public static void CleanupOldExe()
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe))
        {
            return;
        }

        TryDelete(exe + ".old");
        TryDelete(exe + ".new");
    }

    /// <summary>Roda "yt-dlp -U" (o próprio yt-dlp se atualiza).</summary>
    public async Task<(string Output, bool Success)> UpdateYtDlpAsync(CancellationToken cancellationToken = default)
    {
        var start = new System.Diagnostics.ProcessStartInfo(_tools.YtDlp, "-U")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        ProcessHelper.HideWindow(start);
        using var process = System.Diagnostics.Process.Start(start);
        if (process is null)
        {
            return (string.Empty, false);
        }

        var output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = await process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return (output.Trim() + error.Trim(), process.ExitCode == 0);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // Ignora.
        }
    }

    private static void TryMove(string source, string dest)
    {
        try
        {
            File.Move(source, dest);
        }
        catch
        {
            // Ignora.
        }
    }
}
