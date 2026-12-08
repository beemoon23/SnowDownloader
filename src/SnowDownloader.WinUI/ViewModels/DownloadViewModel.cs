using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using SnowDownloader.Core.Models;
using SnowDownloader.Core.Services;
using SnowDownloader.WinUI.Services;
using Windows.ApplicationModel.DataTransfer;

namespace SnowDownloader.WinUI.ViewModels;

/// <summary>ViewModel da aba Baixar. Portado da lógica de main.go (aba Baixar).</summary>
public sealed class DownloadViewModel : ViewModelBase
{
    private readonly MainViewModel _main;
    private string _urlText = string.Empty;
    private bool _showOptions;

    public DownloadViewModel(MainViewModel main)
    {
        _main = main;
        Jobs = new ObservableCollection<JobItem>();

        PasteAndDownloadCommand = new AsyncRelayCommand(() => PasteAndDownloadAsync(App.CurrentWindow()), OnError);
        DownloadCommand = new AsyncRelayCommand(() => AddUrlsAsync(App.CurrentWindow(), UrlText, silent: false), OnError);
        BrowseFolderCommand = new AsyncRelayCommand(() => BrowseDestinationFolderAsync(App.CurrentWindow()), OnError);
        OpenFolderCommand = new RelayCommand(() => OpenDestinationFolder());
        ClearHistoryCommand = new AsyncRelayCommand(() => ClearHistoryAsync(App.CurrentWindow()), OnError);
        CancelSelectedCommand = new RelayCommand(() =>
        {
            foreach (var job in SelectedJobs.ToList())
            {
                Downloads.Cancel(job);
            }
        }, () => SelectedJobs.Count > 0);
        RetrySelectedCommand = new RelayCommand(() => Downloads.Retry(SelectedJobs));
        ClearDoneCommand = new RelayCommand(() => { Downloads.ClearDone(); RefreshJobs(); });
        RemoveSelectedCommand = new RelayCommand(() => { Downloads.Remove(SelectedJobs); RefreshJobs(); });
        OpenFileCommand = new RelayCommand(() => OpenSelected());
        ShowInFolderCommand = new RelayCommand(() => ShowSelectedInFolder());
        CopyLinksCommand = new RelayCommand(() => CopySelectedLinks());
        UpdateYtDlpCommand = new AsyncRelayCommand(() => _main.UpdateYtDlpAsync(App.CurrentWindow()), OnError);
        UpdateAppCommand = new AsyncRelayCommand(() => _main.CheckAppUpdateAsync(App.CurrentWindow(), manual: true), OnError);

        // A pasta de destino agora fica sempre visível (correção do bug da
        // versão Go, onde ela ficava escondida atrás de "Mostrar opções").
        OutDir = _main.Settings.OutDir;
    }

    private DownloadEngine Downloads => _main.Downloads;
    private AppSettings Settings => _main.Settings;

    public ObservableCollection<JobItem> Jobs { get; }

    /// <summary>Itens selecionados na lista (preenchido pela View).</summary>
    public IList<JobItem> SelectedJobs { get; set; } = new List<JobItem>();

    /// <summary>Pedem à View para trocar para a aba Converter.</summary>
    public event Action? RequestSwitchToConvert;

    private void OnError(Exception ex) => _main.StatusText = "Erro: " + ex.Message;

    // ---- Campos ligados à tela (espelham AppSettings) ----

    public string UrlText
    {
        get => _urlText;
        set => SetField(ref _urlText, value);
    }

    public string OutDir
    {
        get => Settings.OutDir;
        set
        {
            Settings.OutDir = value;
            OnPropertyChanged();
            _main.SaveSettings();
        }
    }

    public int QualityIndex
    {
        get => Settings.Quality;
        set { Settings.Quality = value; OnPropertyChanged(); _main.SaveSettings(); }
    }

    public int CookiesIndex
    {
        get => Settings.Cookies;
        set { Settings.Cookies = value; OnPropertyChanged(); _main.SaveSettings(); }
    }

    public int ConcurrencyIndex
    {
        get => Settings.Concurrency;
        set { Settings.Concurrency = value; OnPropertyChanged(); _main.SaveSettings(); }
    }

    public bool Thumbnail
    {
        get => Settings.Thumbnail;
        set { Settings.Thumbnail = value; OnPropertyChanged(); _main.SaveSettings(); }
    }

    public bool Subtitles
    {
        get => Settings.Subtitles;
        set { Settings.Subtitles = value; OnPropertyChanged(); _main.SaveSettings(); }
    }

    public bool Playlist
    {
        get => Settings.Playlist;
        set { Settings.Playlist = value; OnPropertyChanged(); _main.SaveSettings(); }
    }

    public bool LiveFromStart
    {
        get => Settings.LiveFromStart;
        set { Settings.LiveFromStart = value; OnPropertyChanged(); _main.SaveSettings(); }
    }

    public string ExtraArgs
    {
        get => Settings.ExtraArgs;
        set { Settings.ExtraArgs = value; OnPropertyChanged(); _main.SaveSettings(); }
    }

    public bool TrayMin
    {
        get => Settings.TrayMin;
        set { Settings.TrayMin = value; OnPropertyChanged(); _main.SaveSettings(); }
    }

    public bool ShowOptions
    {
        get => _showOptions;
        set => SetField(ref _showOptions, value);
    }

    public IReadOnlyList<string> QualityNames => YtDlpService.QualityNames();
    public IReadOnlyList<string> CookieNames => YtDlpService.CookieNames();
    public IReadOnlyList<string> ConcurrencyNames => new[] { "1", "2", "3", "4" };

    // ---- Comandos ----

    public AsyncRelayCommand PasteAndDownloadCommand { get; }
    public AsyncRelayCommand DownloadCommand { get; }
    public AsyncRelayCommand BrowseFolderCommand { get; }
    public RelayCommand OpenFolderCommand { get; }
    public AsyncRelayCommand ClearHistoryCommand { get; }
    public RelayCommand CancelSelectedCommand { get; }
    public RelayCommand RetrySelectedCommand { get; }
    public RelayCommand ClearDoneCommand { get; }
    public RelayCommand RemoveSelectedCommand { get; }
    public RelayCommand OpenFileCommand { get; }
    public RelayCommand ShowInFolderCommand { get; }
    public RelayCommand CopyLinksCommand { get; }
    public AsyncRelayCommand UpdateYtDlpCommand { get; }
    public AsyncRelayCommand UpdateAppCommand { get; }

    // ---- Fluxo principal ----

    /// <summary>
    /// Lê os links da caixa de texto. silent=true é o modo "colou e foi":
    /// não abre janelinhas de aviso.
    /// </summary>
    public async Task AddUrlsAsync(Window? window, string text, bool silent)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var urls = UrlHelper.ExtractUrls(text);
        if (urls.Count == 0)
        {
            if (silent)
            {
                _main.StatusText = "Não achei um link (http:// ou https://) no que você colou.";
            }
            else
            {
                await DialogHelper.ShowMessageAsync(window, "SnowDownloader",
                    "Cole pelo menos um link (começando com http:// ou https://).");
            }

            return;
        }

        if (await EnqueueAsync(window, urls))
        {
            UrlText = string.Empty;
        }
    }

    /// <summary>Coloca os links na fila e já começa a baixar.</summary>
    public async Task<bool> EnqueueAsync(Window? window, IEnumerable<string> urls)
    {
        // CORREÇÃO DO BUG DA VERSÃO GO: a pasta de destino ficava escondida
        // atrás de "Mostrar opções" (fechado por padrão) e vazia na primeira
        // execução — clicar em Baixar só mostrava um aviso. Agora a pasta é
        // um campo sempre visível e, se estiver vazia, o seletor de pastas
        // abre na hora, em vez de só avisar.
        if (string.IsNullOrWhiteSpace(OutDir))
        {
            var picked = await PickerHelper.PickFolderAsync(window, "Escolha a pasta de destino");
            if (picked is null)
            {
                _main.StatusText = "Escolha a pasta de destino para baixar.";
                return false;
            }

            OutDir = picked;
        }

        var options = CurrentOptions();
        string section;
        try
        {
            section = UrlHelper.BuildSectionArg(SectionEnabled, SectionFrom, SectionTo);
        }
        catch (ArgumentException ex)
        {
            await DialogHelper.ShowMessageAsync(window, "SnowDownloader", ex.Message);
            return false;
        }

        options.Section = section;

        var (fresh, skipped) = Downloads.FilterNew(urls);
        if (fresh.Count > 0)
        {
            fresh = await AskHistoryAsync(window, fresh);
        }

        if (fresh.Count == 0)
        {
            _main.StatusText = skipped > 0 ? "Esse link já está na lista." : "Nada novo para baixar.";
            return true;
        }

        Downloads.MaxConcurrent = ConcurrencyIndex + 1;
        var added = Downloads.Enqueue(fresh, options);
        foreach (var job in added)
        {
            Jobs.Add(job);
        }

        _main.SaveSettings();
        _main.StatusText = $"{added.Count} link(s) na fila — baixando…" +
            (skipped > 0 ? $" ({skipped} repetido(s) ignorado(s))" : string.Empty);
        return true;
    }

    /// <summary>Avisa dos links que já foram baixados antes e pergunta se quer baixar de novo.</summary>
    private async Task<IReadOnlyList<string>> AskHistoryAsync(Window window, IReadOnlyList<string> urls)
    {
        var dups = new List<string>();
        var lines = new List<string>();
        foreach (var url in urls)
        {
            if (_main.HistoryStore.TryGet(url, out var entry))
            {
                dups.Add(UrlHelper.NormalizeUrl(url));
                var name = string.IsNullOrEmpty(entry.Title) ? url : entry.Title;
                lines.Add($"• {YtDlpService.Shorten(name, 60)} ({DateTimeOffset.FromUnixTimeSeconds(entry.When):dd/MM/yyyy})");
            }
        }

        if (dups.Count == 0)
        {
            return urls;
        }

        var shown = lines.Take(8).ToList();
        if (lines.Count > 8)
        {
            shown.Add($"… e mais {lines.Count - 8}");
        }

        var yes = await DialogHelper.ShowConfirmAsync(window, "SnowDownloader",
            $"{dups.Count} link(s) já foi(ram) baixado(s) antes:\n\n{string.Join("\n", shown)}\n\nBaixar de novo mesmo assim?");
        if (yes)
        {
            return urls;
        }

        var dupSet = new HashSet<string>(dups, StringComparer.Ordinal);
        return urls.Where(u => !dupSet.Contains(UrlHelper.NormalizeUrl(u))).ToList();
    }

    /// <summary>Botão "Colar e baixar": pega o que está copiado e já começa.</summary>
    public async Task PasteAndDownloadAsync(Window? window)
    {
        var content = Clipboard.GetContent();
        if (content is null || !content.Contains(StandardDataFormats.Text))
        {
            _main.StatusText = "Nada copiado ainda. Copie um link primeiro.";
            return;
        }

        var text = (await content.GetTextAsync()).Trim();
        if (text.Length == 0)
        {
            _main.StatusText = "Nada copiado ainda. Copie um link primeiro.";
            return;
        }

        var current = UrlText.TrimEnd('\r', '\n', ' ');
        UrlText = (current.Length > 0 ? current + "\r\n" : string.Empty) + text;
        await AddUrlsAsync(window, UrlText, silent: false);
    }

    public async Task BrowseDestinationFolderAsync(Window? window)
    {
        var picked = await PickerHelper.PickFolderAsync(window, "Escolha a pasta de destino", OutDir);
        if (picked is not null)
        {
            OutDir = picked;
        }
    }

    public void OpenDestinationFolder()
    {
        var dir = OutDir.Trim();
        if (dir.Length == 0)
        {
            _main.StatusText = "Escolha a pasta de destino primeiro.";
            return;
        }

        Directory.CreateDirectory(dir);
        ProcessHelper.OpenFolder(dir);
    }

    public async Task ClearHistoryAsync(Window? window)
    {
        var count = _main.HistoryStore.Count;
        if (count == 0)
        {
            await DialogHelper.ShowMessageAsync(window, "SnowDownloader", "O histórico já está vazio.");
            return;
        }

        var yes = await DialogHelper.ShowConfirmAsync(window, "SnowDownloader",
            $"Apagar o histórico de {count} vídeo(s) baixado(s)?\n\nOs arquivos baixados não são apagados, só a memória de \"já baixei esse link\".");
        if (yes)
        {
            _main.HistoryStore.Clear();
            _main.StatusText = "Histórico apagado.";
        }
    }

    // ---- Opções de trecho (section) ----

    public bool SectionEnabled { get; set; }
    public string SectionFrom { get; set; } = string.Empty;
    public string SectionTo { get; set; } = string.Empty;

    // ---- Ações da lista ----

    private JobOptions CurrentOptions() => new()
    {
        OutDir = OutDir.Trim(),
        Quality = QualityIndex,
        Cookies = CookiesIndex,
        Thumbnail = Thumbnail,
        Subtitles = Subtitles,
        Playlist = Playlist,
        LiveFromStart = LiveFromStart,
        ExtraArgs = ExtraArgs.Trim(),
    };

    private void RefreshJobs()
    {
        Jobs.Clear();
        foreach (var job in Downloads.Items)
        {
            Jobs.Add(job);
        }
    }

    private JobItem? FirstFile(out string status)
    {
        status = string.Empty;
        var selected = SelectedJobs.FirstOrDefault();
        if (selected is null)
        {
            return null;
        }

        if (selected.State != JobState.Done)
        {
            status = "Esse item ainda não terminou.";
            return null;
        }

        if (string.IsNullOrEmpty(selected.FilePath) || !File.Exists(selected.FilePath))
        {
            status = "Não encontrei o arquivo (foi movido ou apagado?).";
            return null;
        }

        return selected;
    }

    private void OpenSelected()
    {
        var job = FirstFile(out var status);
        if (job is not null)
        {
            ProcessHelper.OpenFile(job.FilePath);
        }
        else if (status.Length > 0)
        {
            _main.StatusText = status;
        }
    }

    private void ShowSelectedInFolder()
    {
        var job = FirstFile(out var status);
        if (job is not null)
        {
            ProcessHelper.ShowInFolder(job.FilePath);
        }
        else if (status.Length > 0)
        {
            _main.StatusText = status;
        }
    }

    private void CopySelectedLinks()
    {
        if (SelectedJobs.Count == 0)
        {
            return;
        }

        var package = new DataPackage();
        package.SetText(string.Join("\r\n", SelectedJobs.Select(j => j.Url)));
        Clipboard.SetContent(package);
        _main.StatusText = $"{SelectedJobs.Count} link(s) copiado(s).";
    }

    /// <summary>Manda o vídeo baixado para o conversor (menu "Converter este arquivo…").</summary>
    public void ConvertSelected()
    {
        var job = FirstFile(out var status);
        if (job is null)
        {
            if (status.Length > 0)
            {
                _main.StatusText = status;
            }

            return;
        }

        RequestSwitchToConvert?.Invoke();
        _ = _main.Convert.AddFilesAsync(new[] { job.FilePath });
    }
}
