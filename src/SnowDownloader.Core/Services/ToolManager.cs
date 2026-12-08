using System.Diagnostics;
using System.IO.Compression;

namespace SnowDownloader.Core.Services;

/// <summary>
/// Caminhos do yt-dlp/ffmpeg e download automático na primeira execução.
/// Portado de tools.go — mesmo layout de pastas do Go.
/// </summary>
public sealed class ToolManager
{
    public const string YtDlpUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe";
    public const string FfmpegUrl = "https://github.com/yt-dlp/FFmpeg-Builds/releases/latest/download/ffmpeg-master-latest-win64-gpl.zip";

    public string Dir { get; }
    public string YtDlp => Path.Combine(Dir, "yt-dlp.exe");
    public string Ffmpeg => Path.Combine(Dir, "ffmpeg.exe");
    public string Ffprobe => Path.Combine(Dir, "ffprobe.exe");

    public ToolManager(string? dir = null)
    {
        Dir = dir ?? PickToolsDir();
    }

    /// <summary>
    /// Usa a pasta "tools" ao lado do .exe (modo portátil). Se não der para
    /// escrever lá (ex.: Program Files), usa %LOCALAPPDATA%.
    /// </summary>
    public static string PickToolsDir()
    {
        var exe = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(exe))
        {
            var dir = Path.Combine(Path.GetDirectoryName(exe)!, "tools");
            try
            {
                Directory.CreateDirectory(dir);
                var probe = Path.Combine(dir, ".write-test");
                File.WriteAllText(probe, string.Empty);
                File.Delete(probe);
                return dir;
            }
            catch
            {
                // Cai para %LOCALAPPDATA%.
            }
        }

        var localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA")
            ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var fallback = Path.Combine(localAppData, "SnowDownloader", "tools");
        Directory.CreateDirectory(fallback);
        return fallback;
    }

    public bool IsReady() => FileExists(YtDlp) && FileExists(Ffmpeg) && FileExists(Ffprobe);

    public static bool FileExists(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists && !info.Attributes.HasFlag(FileAttributes.Directory) && info.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Baixa yt-dlp e ffmpeg na primeira execução.</summary>
    public async Task EnsureToolsAsync(
        Action<string>? onStatus = null,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Dir);

        if (!FileExists(YtDlp))
        {
            onStatus?.Invoke("Baixando yt-dlp (só na primeira vez)…");
            await DownloadFileAsync(YtDlpUrl, YtDlp, (done, total) =>
                onStatus?.Invoke($"Baixando yt-dlp… {Human(done, total)}"), cancellationToken);
        }

        if (!FileExists(Ffmpeg) || !FileExists(Ffprobe))
        {
            var zipPath = Path.Combine(Dir, "ffmpeg.zip");
            onStatus?.Invoke("Baixando ffmpeg (só na primeira vez, ~150 MB)…");
            await DownloadFileAsync(FfmpegUrl, zipPath, (done, total) =>
                onStatus?.Invoke($"Baixando ffmpeg… {Human(done, total)}"), cancellationToken);

            onStatus?.Invoke("Extraindo ffmpeg…");
            ExtractFfmpeg(zipPath, Dir);
            File.Delete(zipPath);
        }
    }

    /// <summary>Tira ffmpeg.exe e ffprobe.exe de dentro do zip.</summary>
    public static void ExtractFfmpeg(string zipPath, string destDir)
    {
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ffmpeg.exe", "ffprobe.exe" };
        var found = 0;
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            var name = Path.GetFileName(entry.FullName);
            if (!wanted.Contains(name))
            {
                continue;
            }

            entry.ExtractToFile(Path.Combine(destDir, name.ToLowerInvariant()), overwrite: true);
            found++;
        }

        if (found < 2)
        {
            throw new InvalidDataException("ffmpeg.exe/ffprobe.exe não encontrados dentro do zip");
        }
    }

    public static string Human(long done, long total)
    {
        static double Mb(long b) => b / 1024.0 / 1024.0;
        return total > 0 ? $"{Mb(done):F0} / {Mb(total):F0} MB" : $"{Mb(done):F0} MB";
    }

    public static async Task DownloadFileAsync(
        string url,
        string dest,
        Action<long, long>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        using var http = new HttpClient();
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength ?? -1;
        var tmp = dest + ".part";
        try
        {
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var target = File.Create(tmp);
            var buffer = new byte[128 * 1024];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                done += read;
                onProgress?.Invoke(done, total);
            }
        }
        catch
        {
            TryDelete(tmp);
            throw;
        }

        if (File.Exists(dest))
        {
            File.Delete(dest);
        }

        File.Move(tmp, dest);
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

    /// <summary>Versão do yt-dlp ("?" quando não dá para rodar).</summary>
    public string YtDlpVersion()
    {
        try
        {
            var start = new ProcessStartInfo(YtDlp, "--version")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
            };
            using var process = Process.Start(start);
            if (process is null)
            {
                return "?";
            }

            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            return output.Length == 0 ? "?" : output;
        }
        catch
        {
            return "?";
        }
    }
}
