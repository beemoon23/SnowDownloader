using System.Diagnostics;
using SnowDownloader.Core.Models;

namespace SnowDownloader.Core.Services;

/// <summary>
/// Fila de downloads e execução do yt-dlp. Portado de engine.go.
/// Levanta eventos; a UI assina e despacha para a thread de interface.
/// </summary>
public sealed class DownloadEngine
{
    private readonly ToolManager _tools;
    private readonly HistoryStore _history;
    private readonly object _lock = new();
    private readonly List<JobItem> _items = new();

    private bool _queueRunning;
    private int _active;
    private int _nextId;

    /// <summary>1 enquanto o yt-dlp está sendo atualizado (a fila espera).</summary>
    public bool YtDlpBusy { get; set; }

    public int MaxConcurrent { get; set; } = 2;

    /// <summary>Disparado quando um job muda (progresso, status, estado).</summary>
    public event Action<JobItem>? JobChanged;

    /// <summary>Disparado para mensagens da barra de status.</summary>
    public event Action<string>? StatusChanged;

    /// <summary>Disparado quando termina/falha um download (balão da bandeja).</summary>
    public event Action<string, string, bool>? NotificationRequested;

    public DownloadEngine(ToolManager tools, HistoryStore history)
    {
        _tools = tools;
        _history = history;
    }

    public IReadOnlyList<JobItem> Items
    {
        get
        {
            lock (_lock)
            {
                return _items.ToList();
            }
        }
    }

    public int Active
    {
        get
        {
            lock (_lock)
            {
                return _active;
            }
        }
    }

    /// <summary>Coloca os links na fila (já filtrados) e acorda o agendador.</summary>
    public IReadOnlyList<JobItem> Enqueue(IEnumerable<string> urls, JobOptions options)
    {
        var added = new List<JobItem>();
        lock (_lock)
        {
            foreach (var url in urls)
            {
                var job = new JobItem
                {
                    Id = ++_nextId,
                    Url = url,
                    Status = "Na fila",
                    Options = options,
                };
                _items.Add(job);
                added.Add(job);
            }
        }

        StartQueue();
        return added;
    }

    /// <summary>
    /// Tira dos links os repetidos e os que já estão na lista (esperando,
    /// baixando ou concluídos). Devolve os novos e quantos foram ignorados.
    /// </summary>
    public (IReadOnlyList<string> New, int Skipped) FilterNew(IEnumerable<string> urls)
    {
        var inList = new HashSet<string>(StringComparer.Ordinal);
        lock (_lock)
        {
            foreach (var item in _items)
            {
                if (item.State is not (JobState.Error or JobState.Canceled))
                {
                    inList.Add(UrlHelper.NormalizeUrl(item.Url));
                }
            }
        }

        var result = new List<string>();
        var skipped = 0;
        foreach (var url in urls)
        {
            var key = UrlHelper.NormalizeUrl(url);
            if (!inList.Add(key))
            {
                skipped++;
                continue;
            }

            result.Add(url);
        }

        return (result, skipped);
    }

    public void Cancel(JobItem job)
    {
        lock (_lock)
        {
            if (job.State is JobState.Done or JobState.Error or JobState.Canceled)
            {
                return;
            }

            job.Canceled = true;
            var wasWaiting = job.State == JobState.Waiting;
            var process = job.Process;
            if (process is { HasExited: false })
            {
                ProcessHelper.KillTree(process.Id);
            }

            if (wasWaiting)
            {
                Finish(job, JobState.Canceled, "Cancelado");
            }
        }
    }

    public void Retry(IEnumerable<JobItem> jobs)
    {
        lock (_lock)
        {
            foreach (var job in jobs)
            {
                if (job.State is JobState.Error or JobState.Canceled)
                {
                    job.State = JobState.Waiting;
                    job.Canceled = false;
                    job.Status = "Na fila";
                    job.Percent = string.Empty;
                    job.Speed = string.Empty;
                    job.Eta = string.Empty;
                    job.PctValue = 0;
                    job.FilePath = string.Empty;
                }
            }
        }

        foreach (var job in jobs)
        {
            JobChanged?.Invoke(job);
        }

        StartQueue();
    }

    public void ClearDone()
    {
        lock (_lock)
        {
            _items.RemoveAll(j => j.State is not (JobState.Waiting or JobState.Running));
        }
    }

    public void Remove(IEnumerable<JobItem> jobs)
    {
        foreach (var job in jobs)
        {
            Cancel(job);
        }

        lock (_lock)
        {
            var drop = new HashSet<JobItem>(jobs);
            _items.RemoveAll(j => drop.Contains(j));
        }
    }

    public void StartQueue()
    {
        lock (_lock)
        {
            if (_queueRunning)
            {
                return;
            }

            _queueRunning = true;
        }

        _ = Task.Run(SchedulerLoopAsync);
    }

    private async Task SchedulerLoopAsync()
    {
        while (true)
        {
            // Espera as ferramentas (yt-dlp/ffmpeg) estarem prontas
            // (e também enquanto o yt-dlp está sendo atualizado). Antes os
            // jobs ficavam parados em "Na fila" sem dizer o porquê — agora
            // a espera aparece na linha do job.
            if (!_tools.IsReady() || YtDlpBusy)
            {
                SetWaitingJobsStatus(YtDlpBusy
                    ? "Atualizando yt-dlp…"
                    : "Baixando ferramentas (yt-dlp/ffmpeg)…");
                await Task.Delay(500);
                continue;
            }

            JobItem? next = null;
            lock (_lock)
            {
                var max = Math.Max(1, MaxConcurrent);
                if (_active < max)
                {
                    next = _items.FirstOrDefault(j => j.State == JobState.Waiting && !j.Canceled);
                    if (next is not null)
                    {
                        next.State = JobState.Running;
                        next.Status = "Iniciando…";
                    }
                }
            }

            if (next is null)
            {
                bool waiting;
                lock (_lock)
                {
                    waiting = _items.Any(j => j.State == JobState.Waiting && !j.Canceled);
                    if (!waiting)
                    {
                        _queueRunning = false;
                        return;
                    }
                }

                await Task.Delay(300);
                continue;
            }

            lock (_lock)
            {
                _active++;
            }

            JobChanged?.Invoke(next);
            var job = next;
            _ = Task.Run(async () =>
            {
                await RunJobAsync(job);
                lock (_lock)
                {
                    _active--;
                }
            });
        }
    }

    /// <summary>Mostra nos jobs em espera o motivo de ainda não começarem.</summary>
    private void SetWaitingJobsStatus(string status)
    {
        List<JobItem> waiting;
        lock (_lock)
        {
            waiting = _items.Where(j => j.State == JobState.Waiting && !j.Canceled).ToList();
            foreach (var job in waiting)
            {
                job.Status = status;
            }
        }

        foreach (var job in waiting)
        {
            JobChanged?.Invoke(job);
        }
    }

    // ---- Log da saída do yt-dlp (para descobrir por que um download trava) ----

    private static readonly object LogLock = new();
    private static string? _ytDlpLogPath;

    /// <summary>
    /// Registra a saída do yt-dlp em %LOCALAPPDATA%\SnowDownloader\yt-dlp.log.
    /// Se um download ficar parado em "Iniciando…", esse arquivo mostra se o
    /// yt-dlp chegou a rodar e onde parou. O log nunca pode quebrar o download.
    /// </summary>
    private static void LogYtDlpLine(JobItem job, string line)
    {
        try
        {
            _ytDlpLogPath ??= Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SnowDownloader", "yt-dlp.log");
            lock (LogLock)
            {
                var info = new FileInfo(_ytDlpLogPath);
                if (info.Exists && info.Length > 2 * 1024 * 1024)
                {
                    File.Delete(_ytDlpLogPath);
                }

                File.AppendAllText(_ytDlpLogPath, $"[{DateTime.Now:HH:mm:ss}] #{job.Id} {line}\n");
            }
        }
        catch
        {
            // Ignora: log nunca pode quebrar o download.
        }
    }

    private async Task RunJobAsync(JobItem job)
    {
        try
        {
            Directory.CreateDirectory(job.Options.OutDir);
        }
        catch (Exception ex)
        {
            Finish(job, JobState.Error, "Erro: não consegui criar a pasta de destino — " + ex.Message);
            return;
        }

        var startInfo = new ProcessStartInfo(_tools.YtDlp)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        ProcessHelper.HideWindow(startInfo);
        foreach (var arg in YtDlpService.BuildArguments(job, _tools.Dir))
        {
            startInfo.ArgumentList.Add(arg);
        }

        LogYtDlpLine(job, "CMD: " + _tools.YtDlp + " " + string.Join(" ", startInfo.ArgumentList));

        Process process;
        try
        {
            process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            lock (_lock)
            {
                if (job.Canceled)
                {
                    Finish(job, JobState.Canceled, "Cancelado");
                    return;
                }

                job.Process = process;
            }

            if (!process.Start())
            {
                Finish(job, JobState.Error, "Erro ao iniciar yt-dlp");
                return;
            }
        }
        catch (Exception ex)
        {
            Finish(job, JobState.Error, "Erro ao iniciar yt-dlp: " + ex.Message);
            return;
        }

        var lastError = string.Empty;
        var readStdout = ReadLinesAsync(process.StandardOutput, line => HandleLine(job, line, ref lastError));
        var readStderr = ReadLinesAsync(process.StandardError, line => HandleLine(job, line, ref lastError));
        await Task.WhenAll(readStdout, readStderr);
        await process.WaitForExitAsync();

        bool wasCanceled;
        lock (_lock)
        {
            wasCanceled = job.Canceled;
            job.Process = null;
        }

        if (wasCanceled)
        {
            Finish(job, JobState.Canceled, "Cancelado");
        }
        else if (process.ExitCode == 0)
        {
            job.Percent = "100%";
            job.Speed = string.Empty;
            job.Eta = string.Empty;
            Finish(job, JobState.Done, "Concluído ✔");
        }
        else
        {
            var message = lastError.Length > 0
                ? "Erro: " + YtDlpService.FriendlyError(lastError)
                : "Erro";
            Finish(job, JobState.Error, message);
        }
    }

    private static async Task ReadLinesAsync(StreamReader reader, Action<string> handleLine)
    {
        string? line;
        while ((line = await reader.ReadLineAsync()) is not null)
        {
            handleLine(line.Trim());
        }
    }

    private void HandleLine(JobItem job, string line, ref string lastError)
    {
        if (line.Length == 0)
        {
            return;
        }

        LogYtDlpLine(job, line);

        var progress = YtDlpService.TryParseProgress(line);
        if (progress is not null)
        {
            job.Percent = progress.Percent;
            job.PctValue = progress.PctValue;
            job.Speed = progress.Speed;
            job.Eta = progress.Eta;
            if (progress.Title is not null)
            {
                job.Title = progress.Title;
            }

            job.Status = progress.IsLive ? "Baixando / gravando…" : "Baixando";
            JobChanged?.Invoke(job);
            return;
        }

        if (line.StartsWith("[Merger]", StringComparison.Ordinal) ||
            line.StartsWith("[VideoRemuxer]", StringComparison.Ordinal))
        {
            SetStatus(job, "Juntando áudio e vídeo…");
        }
        else if (line.StartsWith("[youtube]", StringComparison.Ordinal) ||
                 line.StartsWith("[info]", StringComparison.Ordinal))
        {
            // O yt-dlp ainda está buscando as informações do vídeo — fase
            // que pode levar alguns segundos e antes ficava só "Iniciando…".
            SetStatus(job, "Buscando informações do vídeo…");
        }
        else if (line.StartsWith("[ExtractAudio]", StringComparison.Ordinal))
        {
            SetStatus(job, "Convertendo áudio…");
        }
        else if (line.StartsWith("[EmbedThumbnail]", StringComparison.Ordinal) ||
                 line.StartsWith("[Metadata]", StringComparison.Ordinal) ||
                 line.StartsWith("[EmbedSubtitle]", StringComparison.Ordinal))
        {
            SetStatus(job, "Finalizando arquivo…");
        }
        else if (line.StartsWith("ERROR:", StringComparison.Ordinal))
        {
            lastError = line;
        }

        // Guarda o caminho do arquivo (o último é o final) para poder abrir depois.
        var path = YtDlpService.PathFromLine(line);
        if (path.Length > 0)
        {
            job.FilePath = path;
        }
    }

    private void SetStatus(JobItem job, string status)
    {
        job.Status = status;
        JobChanged?.Invoke(job);
    }

    private void Finish(JobItem job, JobState state, string status)
    {
        job.State = state;
        job.Status = status;
        if (state != JobState.Done)
        {
            job.Speed = string.Empty;
            job.Eta = string.Empty;
        }

        if (state == JobState.Done)
        {
            job.PctValue = 100;
        }

        var name = string.IsNullOrEmpty(job.Title) ? job.Url : job.Title;
        JobChanged?.Invoke(job);

        // Anota no histórico (para avisar se o mesmo link for colado de novo).
        if (state == JobState.Done)
        {
            _history.Add(job.Url, job.Title, job.FilePath);
        }

        switch (state)
        {
            case JobState.Done:
                NotificationRequested?.Invoke("Download concluído", YtDlpService.Shorten(name, 90), false);
                break;
            case JobState.Error:
                NotificationRequested?.Invoke("Falha no download", YtDlpService.Shorten(name, 70) + "\n" + status, true);
                break;
        }
    }

    public void SetStatus(string message) => StatusChanged?.Invoke(message);
}
