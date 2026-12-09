using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using SnowDownloader.Core.Services;
using SnowDownloader.WinUI.Services;
using SnowDownloader.WinUI.ViewModels;

namespace SnowDownloader.WinUI;

/// <summary>Aplicativo WinUI 3 desempacotado (um único .exe, como a versão Go).</summary>
public partial class App : Application
{
    private Window? _window;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    public static MainViewModel ViewModel { get; } = new();

    /// <summary>A janela principal (para diálogos e seletores de arquivo).</summary>
    public static Window? CurrentWindow() => (Current as App)?._window;

    public App()
    {
        InitializeComponent();

        // Sem isso, uma exceção no arranque vira APPCRASH silencioso
        // (0xc000027b em Microsoft.UI.Xaml.dll) e ninguém sabe o motivo.
        // O log fica em %LOCALAPPDATA%\SnowDownloader\crash.log.
        UnhandledException += (_, e) =>
        {
            CrashLogger.Write(e.Exception, "UnhandledException (WinUI)");
            ShowCrashMessage(e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                CrashLogger.Write(ex, "UnhandledException (AppDomain)");
                ShowCrashMessage(ex);
            }
        };
    }

    private static void ShowCrashMessage(Exception ex)
    {
        try
        {
            MessageBoxW(IntPtr.Zero,
                "O SnowDownloader fechou com um erro:\n\n" + ex.Message +
                "\n\nDetalhes salvos em:\n" + CrashLogger.LogPath,
                "SnowDownloader — erro ao abrir", 0x10);
        }
        catch
        {
            // Ignora: mostrar o erro não pode derrubar o app.
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            Launch();
        }
        catch (Exception ex)
        {
            // Exceção no arranque (janela, bandeja, notificações) também
            // virava APPCRASH silencioso. Registra antes de sair.
            CrashLogger.Write(ex, "OnLaunched");
            ShowCrashMessage(ex);
            throw;
        }
    }

    private void Launch()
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
