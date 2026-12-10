using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using SnowDownloader.Core.Models;
using SnowDownloader.Core.Services;
using SnowDownloader.WinUI.Services;
using Windows.ApplicationModel.DataTransfer;

namespace SnowDownloader.WinUI.ViewModels;

/// <summary>ViewModel da aba Converter. Portado da lógica de main.go (aba Converter).</summary>
public sealed class ConvertViewModel : ViewModelBase
{
    private readonly MainViewModel _main;

    public ConvertViewModel(MainViewModel main)
    {
        _main = main;
        Jobs = new ObservableCollection<JobItem>();

        AddFilesCommand = new AsyncRelayCommand(() => AddFilesDialogAsync(App.CurrentWindow()), OnError);
        BrowseOutputCommand = new AsyncRelayCommand(() => BrowseOutputFolderAsync(App.CurrentWindow()), OnError);
        CancelSelectedCommand = new RelayCommand(() =>
        {
            foreach (var job in SelectedJobs.ToList())
            {
                Conversions.Cancel(job);
            }
        }, () => SelectedJobs.Count > 0);
        RetrySelectedCommand = new RelayCommand(() => Conversions.Retry(SelectedJobs));
        ClearDoneCommand = new RelayCommand(() => { Conversions.ClearDone(); RefreshJobs(); });
        RemoveSelectedCommand = new RelayCommand(() => { Conversions.Remove(SelectedJobs); RefreshJobs(); });
        OpenFileCommand = new RelayCommand(() => OpenSelected());
        ShowInFolderCommand = new RelayCommand(() => ShowSelectedInFolder());
        CopyPathsCommand = new RelayCommand(() => CopySelectedPaths());
    }

    private ConversionEngine Conversions => _main.Conversions;
    private AppSettings Settings => _main.Settings;

    public ObservableCollection<JobItem> Jobs { get; }

    /// <summary>Itens selecionados na lista (preenchido pela View).</summary>
    public IList<JobItem> SelectedJobs { get; set; } = new List<JobItem>();

    private void OnError(Exception ex) => _main.StatusText = "Erro: " + ex.Message;

    // ---- Campos ligados à tela (espelham AppSettings) ----

    public int FormatIndex
    {
        get => Settings.ConvFormat;
        set
        {
            Settings.ConvFormat = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FormatHint));
            _main.SaveSettings();
        }
    }

    public string FormatHint => ConversionPresets.Get(Settings.ConvFormat).Hint;

    public bool SameDir
    {
        get => Settings.ConvSameDir;
        set
        {
            Settings.ConvSameDir = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(OutputEnabled));
            _main.SaveSettings();
        }
    }

    public bool OutputEnabled => !Settings.ConvSameDir;

    public string ConvOutDir
    {
        get => Settings.ConvOutDir;
        set { Settings.ConvOutDir = value; OnPropertyChanged(); _main.SaveSettings(); }
    }

    public IReadOnlyList<string> FormatNames => ConversionPresets.Names();

    // ---- Comandos ----

    public AsyncRelayCommand AddFilesCommand { get; }
    public AsyncRelayCommand BrowseOutputCommand { get; }
    public RelayCommand CancelSelectedCommand { get; }
    public RelayCommand RetrySelectedCommand { get; }
    public RelayCommand ClearDoneCommand { get; }
    public RelayCommand RemoveSelectedCommand { get; }
    public RelayCommand OpenFileCommand { get; }
    public RelayCommand ShowInFolderCommand { get; }
    public RelayCommand CopyPathsCommand { get; }

    // ---- Fluxo principal ----

    public async Task AddFilesDialogAsync(Window? window)
    {
        if (window is null)
        {
            return;
        }

        var files = await PickerHelper.PickMediaFilesAsync(window);
        if (files is not null)
        {
            await AddFilesAsync(files);
        }
    }

    /// <summary>Põe arquivos (ou pastas) na fila de conversão com o formato escolhido.</summary>
    public Task AddFilesAsync(IEnumerable<string> paths)
    {
        var pathsList = paths.ToList();
        if (pathsList.Count == 0)
        {
            return Task.CompletedTask;
        }

        if (!SameDir && string.IsNullOrWhiteSpace(ConvOutDir))
        {
            _main.StatusText = "Escolha a pasta de saída (ou marque \"Salvar na mesma pasta do arquivo original\").";
            return Task.CompletedTask;
        }

        var options = new ConversionOptions
        {
            Format = FormatIndex,
            SameDir = SameDir,
            OutDir = ConvOutDir.Trim(),
        };
        var added = Conversions.AddFiles(pathsList, options);
        if (added == 0)
        {
            _main.StatusText = "Nenhum arquivo novo para converter (já estão na fila, ou a pasta não tem vídeo/áudio).";
            return Task.CompletedTask;
        }

        // Sincroniza a lista da tela com a fila do motor.
        RefreshJobs();
        _main.SaveSettings();
        var format = ConversionPresets.Get(options.Format);
        _main.StatusText = $"{added} arquivo(s) na fila — convertendo para: {format.Name}";
        return Task.CompletedTask;
    }

    public async Task BrowseOutputFolderAsync(Window? window)
    {
        if (window is null)
        {
            return;
        }

        var picked = await PickerHelper.PickFolderAsync(window, "Escolha a pasta de saída", ConvOutDir);
        if (picked is not null)
        {
            ConvOutDir = picked;
        }
    }

    // ---- Ações da lista ----

    private void RefreshJobs()
    {
        Jobs.Clear();
        foreach (var job in Conversions.Items)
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

    private void CopySelectedPaths()
    {
        if (SelectedJobs.Count == 0)
        {
            return;
        }

        var package = new DataPackage();
        package.SetText(string.Join("\r\n", SelectedJobs.Select(j => j.Url)));
        Clipboard.SetContent(package);
        _main.StatusText = $"{SelectedJobs.Count} caminho(s) copiado(s).";
    }
}
