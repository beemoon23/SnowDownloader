using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SnowDownloader.Core.Models;

/// <summary>Estado de um item da fila (download ou conversão).</summary>
public enum JobState
{
    Waiting,
    Running,
    Done,
    Error,
    Canceled
}

/// <summary>
/// "Foto" das opções da aba Baixar no momento em que o link entrou na fila.
/// Mesmos campos do <c>jobOptions</c> do Go.
/// </summary>
public sealed class JobOptions
{
    public string OutDir { get; set; } = string.Empty;
    public int Quality { get; set; }
    public int Cookies { get; set; }
    public bool Thumbnail { get; set; }
    public bool Subtitles { get; set; }
    public bool Playlist { get; set; }
    public bool LiveFromStart { get; set; }
    public string ExtraArgs { get; set; } = string.Empty;

    /// <summary>Valor de --download-sections ("*1:30-5:00"); "" = vídeo inteiro.</summary>
    public string Section { get; set; } = string.Empty;
}

/// <summary>"Foto" das opções do conversor no momento em que o arquivo entrou na fila.</summary>
public sealed class ConversionOptions
{
    /// <summary>Índice em <see cref="ConversionPresets.Formats"/>.</summary>
    public int Format { get; set; }

    /// <summary>Salvar na mesma pasta do arquivo original.</summary>
    public bool SameDir { get; set; } = true;

    /// <summary>Pasta de saída quando <see cref="SameDir"/> é falso.</summary>
    public string OutDir { get; set; } = string.Empty;
}

/// <summary>
/// Um item da fila. O conversor reaproveita o mesmo tipo: <see cref="Url"/>
/// guarda o caminho do arquivo de origem, <see cref="Title"/> o nome dele e
/// <see cref="FilePath"/> o arquivo gerado.
/// </summary>
public sealed class JobItem : INotifyPropertyChanged
{
    public int Id { get; set; }
    public string Url { get; set; } = string.Empty;

    private string _title = string.Empty;
    public string Title { get => _title; set => SetField(ref _title, value); }

    private string _status = "Na fila";
    public string Status { get => _status; set => SetField(ref _status, value); }

    private string _percent = string.Empty;
    public string Percent { get => _percent; set => SetField(ref _percent, value); }

    private string _speed = string.Empty;
    public string Speed { get => _speed; set => SetField(ref _speed, value); }

    private string _eta = string.Empty;
    public string Eta { get => _eta; set => SetField(ref _eta, value); }

    private JobState _state = JobState.Waiting;
    public JobState State { get => _state; set => SetField(ref _state, value); }

    public JobOptions Options { get; set; } = new();
    public ConversionOptions Conversion { get; set; } = new();

    private string _filePath = string.Empty;
    public string FilePath { get => _filePath; set => SetField(ref _filePath, value); }

    /// <summary>0..100 para a barra de progresso; -1 = sem porcentagem (live).</summary>
    private double _pctValue;
    public double PctValue { get => _pctValue; set => SetField(ref _pctValue, value); }

    internal bool Canceled { get; set; }
    internal System.Diagnostics.Process? Process { get; set; }

    /// <summary>Texto mostrado na primeira coluna: título, ou o link/caminho.</summary>
    public string DisplayName => string.IsNullOrEmpty(Title) ? Url : Title;

    /// <summary>Valor da barra de progresso limitado a 0..100 (lives não têm porcentagem).</summary>
    public double ProgressValue => PctValue < 0 ? 0 : PctValue > 100 ? 100 : PctValue;

    /// <summary>True quando não há porcentagem (ex.: live gravando).</summary>
    public bool IsProgressIndeterminate => PctValue < 0;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        if (name == nameof(Title) || name == nameof(Url))
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayName)));
        }

        if (name == nameof(PctValue))
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ProgressValue)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsProgressIndeterminate)));
        }
    }
}
