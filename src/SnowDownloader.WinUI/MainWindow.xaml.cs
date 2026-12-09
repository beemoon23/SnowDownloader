using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using SnowDownloader.Core.Services;
using SnowDownloader.WinUI.Services;
using SnowDownloader.WinUI.ViewModels;

namespace SnowDownloader.WinUI;

/// <summary>Janela principal: abas Baixar/Converter, barra de status e bandeja.</summary>
public sealed partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = App.ViewModel;
    private TrayIconService? _tray;
    private bool _trayHinted;

    public MainWindow()
    {
        InitializeComponent();
        // Window não tem DataContext no WinUI 3 — ele fica no conteúdo raiz.
        ((FrameworkElement)Content).DataContext = _viewModel;
        Title = _viewModel.WindowTitle;

        try
        {
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(TitleBar);
        }
        catch (Exception ex)
        {
            // Barra de título personalizada é cosmética: sem ela o app
            // abre com a barra padrão em vez de fechar silenciosamente.
            CrashLogger.Write(ex, "SetTitleBar");
        }

        try
        {
            SystemBackdrop = new MicaBackdrop();
        }
        catch
        {
            // Mica indisponível (Windows 10, por exemplo): segue com o fundo violeta.
        }

        AppWindow.Resize(new Windows.Graphics.SizeInt32(1180, 790));

        _viewModel.Download.RequestSwitchToConvert += () => MainTabs.SelectedIndex = 1;

        var iconPath = Path.Combine(AppContext.BaseDirectory, "SnowDownloader.ico");
        try
        {
            // A bandeja subclassifica a janela com Win32 (SetWindowLongPtr).
            // Se isso falhar, o app abre sem bandeja em vez de fechar
            // silenciosamente com APPCRASH no arranque.
            _tray = new TrayIconService(this, iconPath);
            _tray.RestoreRequested += () => _tray?.Restore();
            _tray.ExitRequested += Close;
        }
        catch (Exception ex)
        {
            CrashLogger.Write(ex, "TrayIconService");
            _tray = null;
        }

        // Minimizar para a bandeja (quando a opção está ligada).
        AppWindow.Changed += OnAppWindowChanged;

        Closed += OnClosed;
    }

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (!_viewModel.Settings.TrayMin)
        {
            return;
        }

        if (sender.Presenter is not OverlappedPresenter presenter)
        {
            return;
        }

        if (presenter.State != OverlappedPresenterState.Minimized)
        {
            return;
        }

        sender.Hide();
        if (!_trayHinted)
        {
            _trayHinted = true;
            NotificationService.Show("SnowDownloader continua rodando",
                "Os downloads seguem aqui na bandeja. Clique no ícone para abrir.", false);
        }
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        // Não deixa yt-dlp/ffmpeg órfãos rodando.
        foreach (var job in _viewModel.Downloads.Items)
        {
            _viewModel.Downloads.Cancel(job);
        }

        foreach (var job in _viewModel.Conversions.Items)
        {
            _viewModel.Conversions.Cancel(job);
        }

        _viewModel.SaveSettings();
        _tray?.Dispose();
        _tray = null;
    }
}
