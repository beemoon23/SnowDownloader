using System.Diagnostics;
using System.Globalization;
using SnowDownloader.Core.Models;

namespace SnowDownloader.Core.Services;

/// <summary>
/// Fila de conversões e execução do ffmpeg. Portado de convert.go.
/// Um arquivo por vez: o ffmpeg já usa todos os núcleos.
/// </summary>
public sealed class ConversionEngine
{
    private readonly ToolManager _tools;
    private readonly object _lock = new();
    private readonly List<JobItem> _items = new();

    private bool _queueRunning;
    private int _nextId;

    public event Action<JobItem>? JobChanged;
    public event Action<string>? StatusChanged;
    public event Action<string, string, bool>? NotificationRequested;

    public ConversionEngine(ToolManager tools)
    {
        _tools = tools;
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

    /// <summary>
    /// Coloca arquivos na fila de conversão e já começa. Devolve quantos entraram.
    /// </summary>
    public int AddFiles(IEnumerable<string> paths, ConversionOptions options)
    {
        var files = ConversionPresets.ExpandPaths(paths);

        var added = 0;
        int from;
        lock (_lock)
        {
            var busy = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in _items)
            {
                if (item.State is JobState.Waiting or JobState.Running)
                {
                    busy.Add(item.Url);
                }
            }

            from = _items.Count;
            foreach (var file in files)
            {
                if (!busy.Add(file))
                {
                    continue;
                }

                _items.Add(new JobItem
                {
                    Id = ++_nextId,
                    Url = file,
                    Title = Path.GetFileName(file),
                    Status = "Na fila",
                    Conversion = options,
                });
                added++;
            }
        }

        if (added > 0)
        {
            StartQueue();
        }

        return added;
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

        _ = Task.Run(ConversionLoopAsync);
    }

    private async Task ConversionLoopAsync()
    {
        while (true)
        {
            // Espera o ffmpeg estar pronto (primeira abertura baixa ele).
            if (!ToolManager.FileExists(_tools.Ffmpeg) || !ToolManager.FileExists(_tools.Ffprobe))
            {
                StatusChanged?.Invoke("Aguardando o ffmpeg ser baixado…");
                await Task.Delay(500);
                continue;
            }

            JobItem? next;
            lock (_lock)
            {
                next = _items.FirstOrDefault(j => j.State == JobState.Waiting && !j.Canceled);
                if (next is not null)
                {
                    next.State = JobState.Running;
                    next.Status = "Iniciando…";
                }
            }

            if (next is null)
            {
                lock (_lock)
                {
                    var pending = _items.Any(j => j.State == JobState.Waiting && !j.Canceled);
                    if (!pending)
                    {
                        _queueRunning = false;
                        return;
                    }
                }

                continue;
            }

            JobChanged?.Invoke(next);
            await RunConversionAsync(next);
        }
    }

    /// <summary>Pergunta ao ffprobe a duração do arquivo, em segundos (0 = não sei).</summary>
    public double ProbeDuration(string path)
    {
        try
        {
            var start = new ProcessStartInfo(_tools.Ffprobe, "-v error -show_entries format=duration -of default=noprint_wrappers=1:nokey=1")
            {
                RedirectStandardOutput = true,
            };
            ProcessHelper.HideWindow(start);
            start.ArgumentList.Add(path);
            using var process = Process.Start(start);
            if (process is null)
            {
                return 0;
            }

            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            if (double.TryParse(output, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds >= 0)
            {
                return seconds;
            }
        }
        catch
        {
            // Ignora: duração desconhecida.
        }

        return 0;
    }

    private async Task RunConversionAsync(JobItem job)
    {
        var source = job.Url;
        var options = job.Conversion;

        if (!File.Exists(source))
        {
            Finish(job, JobState.Error, "Erro: o arquivo de origem não foi encontrado");
            return;
        }

        var format = ConversionPresets.Get(options.Format);
        var outDir = Path.GetDirectoryName(source)!;
        if (!options.SameDir && !string.IsNullOrWhiteSpace(options.OutDir))
        {
            outDir = options.OutDir;
        }

        try
        {
            Directory.CreateDirectory(outDir);
        }
        catch (Exception ex)
        {
            Finish(job, JobState.Error, "Erro: não consegui criar a pasta de saída — " + ex.Message);
            return;
        }

        var output = ConversionPresets.UniqueOutputPath(outDir, source, format);

        var duration = ProbeDuration(source);
        if (format.MaxSec > 0 && (duration == 0 || duration > format.MaxSec))
        {
            duration = format.MaxSec;
        }

        var startInfo = new ProcessStartInfo(_tools.Ffmpeg)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        ProcessHelper.HideWindow(startInfo);
        foreach (var arg in ConversionPresets.BuildArguments(source, output, format))
        {
            startInfo.ArgumentList.Add(arg);
        }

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
                Finish(job, JobState.Error, "Erro ao iniciar o ffmpeg");
                return;
            }
        }
        catch (Exception ex)
        {
            Finish(job, JobState.Error, "Erro ao iniciar o ffmpeg: " + ex.Message);
            return;
        }

        // O ffmpeg escreve os erros no stderr; guarda para traduzir no fim.
        var errorTask = process.StandardError.ReadToEndAsync();

        var current = 0.0;
        var speedText = string.Empty;
        string? line;
        while ((line = await process.StandardOutput.ReadLineAsync()) is not null)
        {
            line = line.Trim();
            var separator = line.IndexOf('=');
            if (separator < 0)
            {
                continue;
            }

            var key = line[..separator];
            var value = line[(separator + 1)..];
            switch (key)
            {
                case "out_time_us":
                case "out_time_ms": // as duas vêm em microssegundos
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var us) && us >= 0)
                    {
                        current = us / 1e6;
                    }

                    break;
                case "speed":
                    speedText = value.Trim();
                    break;
                case "progress":
                {
                    // Fim de um bloco de informações: atualiza a tela.
                    var percent = "—";
                    var pctValue = -1.0;
                    var eta = "—";
                    if (duration > 0)
                    {
                        pctValue = current / duration * 100;
                        if (pctValue > 99.9)
                        {
                            pctValue = 99.9;
                        }

                        percent = $"{pctValue:F1}%";
                        if (double.TryParse(speedText.TrimEnd('x'), NumberStyles.Float, CultureInfo.InvariantCulture, out var speed) && speed > 0)
                        {
                            eta = ConversionPresets.FormatEta((duration - current) / speed);
                        }
                    }

                    var speedDisplay = string.IsNullOrEmpty(speedText) || speedText.Equals("N/A", StringComparison.OrdinalIgnoreCase)
                        ? "—"
                        : speedText;
                    job.Percent = percent;
                    job.PctValue = pctValue;
                    job.Speed = speedDisplay;
                    job.Eta = eta;
                    job.Status = "Convertendo";
                    JobChanged?.Invoke(job);
                    break;
                }
            }
        }

        var errorText = await errorTask;
        await process.WaitForExitAsync();

        bool wasCanceled;
        lock (_lock)
        {
            wasCanceled = job.Canceled;
            job.Process = null;
        }

        if (wasCanceled)
        {
            TryDelete(output);
            Finish(job, JobState.Canceled, "Cancelado");
        }
        else if (process.ExitCode == 0)
        {
            job.FilePath = output;
            Finish(job, JobState.Done, "Concluído ✔");
        }
        else
        {
            TryDelete(output); // não deixa arquivo pela metade
            Finish(job, JobState.Error, "Erro: " + ConversionPresets.FriendlyConversionError(errorText));
        }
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

    private void Finish(JobItem job, JobState state, string status)
    {
        job.State = state;
        job.Status = status;
        job.Speed = string.Empty;
        job.Eta = string.Empty;
        if (state == JobState.Done)
        {
            job.PctValue = 100;
            job.Percent = "100%";
        }

        var name = job.Title;
        JobChanged?.Invoke(job);

        switch (state)
        {
            case JobState.Done:
                NotificationRequested?.Invoke("Conversão concluída", YtDlpService.Shorten(name, 90), false);
                break;
            case JobState.Error:
                NotificationRequested?.Invoke("Falha na conversão", YtDlpService.Shorten(name, 70) + "\n" + status, true);
                break;
        }
    }
}
