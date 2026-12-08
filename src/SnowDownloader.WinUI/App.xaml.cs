using Microsoft.UI.Xaml;
using SnowDownloader.Core.Services;
using SnowDownloader.WinUI.Services;
using SnowDownloader.WinUI.ViewModels;

namespace SnowDownloader.WinUI;

/// <summary>Aplicativo WinUI 3 desempacotado (um único .exe, como a versão Go).</summary>
public partial class App : Application
{
    private Window? _window;

    public static MainViewModel ViewModel { get; } = new();

    /// <summary>A janela principal (para diálogos e seletores de arquivo).</summary>
    public static Window? CurrentWindow() => (Current as App)?._window;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        UpdateService.CleanupOldExe();

        // As notificações só funcionam depois do registro — TryRegister()
        // nunca era chamado, então NotificationService.Show() sempre saía
        // cedo e nenhum balão aparecia. Em app desempacotado o registro
        // pode falhar; nesse caso ele é ignorado silenciosamente.
        NotificationService.TryRegister();

        _window = new MainWindow();
        _window.Activate();

        // Ícone da janela (o snow.ico vai junto do .exe).
        var iconPath = Path.Combine(AppContext.BaseDirectory, "SnowDownloader.ico");
        if (File.Exists(iconPath))
        {
            _window.AppWindow.SetIcon(iconPath);
        }

        // Inicialização em segundo plano: baixa yt-dlp/ffmpeg na primeira vez,
        // atualiza o yt-dlp (1x por semana) e procura versão nova do app.
        _ = ViewModel.InitializeAsync(_window);
    }
}
