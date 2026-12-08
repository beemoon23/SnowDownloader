using Microsoft.UI.Xaml;
using SnowDownloader.Core.Models;
using SnowDownloader.Core.Services;
using SnowDownloader.WinUI.Services;

namespace SnowDownloader.WinUI.ViewModels;

/// <summary>
/// ViewModel principal: dono dos serviços compartilhados (ferramentas,
/// configurações, histórico, filas, atualização) e da barra de status.
/// </summary>
public sealed class MainViewModel : ViewModelBase
{
    private string _statusText = "Preparando…";
    private bool _toolsReady;

    public MainViewModel()
    {
        SettingsStore = new SettingsStore();
        HistoryStore = new HistoryStore();
        Tools = new ToolManager();
        Updates = new UpdateService(Tools);
        Downloads = new DownloadEngine(Tools, HistoryStore);
        Conversions = new ConversionEngine(Tools);
        Settings = SettingsStore.Load();

        Download = new DownloadViewModel(this);
        Convert = new ConvertViewModel(this);

        Downloads.StatusChanged += text => StatusText = text;
        Conversions.StatusChanged += text => StatusText = text;
        Downloads.NotificationRequested += (title, message, isError) =>
            NotificationService.Show(title, message, isError);
        Conversions.NotificationRequested += (title, message, isError) =>
            NotificationService.Show(title, message, isError);
    }

    public SettingsStore SettingsStore { get; }
    public HistoryStore HistoryStore { get; }
    public ToolManager Tools { get; }
    public UpdateService Updates { get; }
    public DownloadEngine Downloads { get; }
    public ConversionEngine Conversions { get; }

    public AppSettings Settings { get; }

    public DownloadViewModel Download { get; }
    public ConvertViewModel Convert { get; }

    public string StatusText
    {
        get => _statusText;
        set => SetField(ref _statusText, value);
    }

    public bool ToolsReady
    {
        get => _toolsReady;
        private set => SetField(ref _toolsReady, value);
    }

    /// <summary>Versão exibida no título da janela (ex.: "SnowDownloader 7e80994").</summary>
    public string WindowTitle => "SnowDownloader" + UpdateService.VersionSuffix() + " — baixe vídeos, lives, reels e áudios";

    /// <summary>
    /// Inicialização em segundo plano: baixa yt-dlp/ffmpeg na primeira vez,
    /// atualiza o yt-dlp (1x por semana) e procura versão nova do app.
    /// </summary>
    public async Task InitializeAsync(Window? window)
    {
        try
        {
            await Tools.EnsureToolsAsync(text => StatusText = text);
            ToolsReady = true;
            StatusText = "yt-dlp " + Tools.YtDlpVersion() + " pronto. É só colar o link.";
        }
        catch (Exception ex)
        {
            StatusText = "Erro ao preparar ferramentas: " + ex.Message;
            if (window is not null)
            {
                await DialogHelper.ShowMessageAsync(window, "SnowDownloader",
                "Não consegui baixar o yt-dlp/ffmpeg:\n\n" + ex.Message +
                "\n\nVerifique a internet/antivírus e reabra o programa.");
            }

            return;
        }

        await AutoChecksAsync(window);
    }

    private async Task AutoChecksAsync(Window window)
    {
        var idle = Downloads.Active == 0;
        if (idle && DateTimeOffset.UtcNow.ToUnixTimeSeconds() - Settings.LastYtDlpCheck > 7 * 24 * 3600)
        {
            StatusText = "Verificando atualização do yt-dlp…";
            var (output, success) = await Updates.UpdateYtDlpAsync();
            _ = output;
            if (success)
            {
                Settings.LastYtDlpCheck = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                SaveSettings();
            }

            StatusText = "yt-dlp " + Tools.YtDlpVersion() + " pronto. É só colar o link.";
        }

        if (UpdateService.BuildId != "dev")
        {
            await CheckAppUpdateAsync(window, manual: false);
        }
    }

    /// <summary>Confere se há versão nova. manual=true também avisa quando não há nada novo.</summary>
    public async Task CheckAppUpdateAsync(Window? window, bool manual)
    {
        UpdateService.RemoteInfo remote;
        try
        {
            remote = await UpdateService.FetchRemoteAsync();
        }
        catch (Exception ex)
        {
            if (manual)
            {
                await DialogHelper.ShowMessageAsync(window, "SnowDownloader",
                    "Não consegui verificar atualização:\n\n" + ex.Message);
            }

            return;
        }

        if (UpdateService.BuildId == "dev")
        {
            if (manual)
            {
                await DialogHelper.ShowMessageAsync(window, "SnowDownloader",
                    "Esta cópia não tem número de versão (foi compilada fora do GitHub), então não dá para comparar.\n\n" +
                    "Baixe uma vez a versão da aba Releases do GitHub. A partir dela, as atualizações passam a ser automáticas.");
            }

            return;
        }

        // A release "latest" ainda publica a versão antiga em Go. Sem
        // esse bloqueio, qualquer SHA diferente era oferecido como
        // "versão nova" e o app WinUI se substituía pelo .exe velho.
        if (!remote.IsWinUi)
        {
            if (manual)
            {
                await DialogHelper.ShowMessageAsync(window, "SnowDownloader",
                    "A atualização automática ainda não está disponível para a versão WinUI: " +
                    "a release \"latest\" do GitHub ainda é a versão antiga em Go.\n\n" +
                    "Baixe a versão WinUI nova pela aba Actions/Artifacts do PR #3 (ou pela Releases, quando houver).");
            }

            return;
        }

        if (UpdateService.SameBuild(remote.Build, UpdateService.BuildId))
        {
            if (manual)
            {
                await DialogHelper.ShowMessageAsync(window, "SnowDownloader",
                    "Você já está com a versão mais recente (" + UpdateService.BuildId + ").");
            }

            return;
        }

        var yes = await DialogHelper.ShowConfirmAsync(window, "SnowDownloader",
            "Tem uma versão nova do SnowDownloader (" + remote.Build + ").\n\n" +
            "Atualizar agora? O programa fecha e abre de novo sozinho.");
        if (!yes)
        {
            return;
        }

        if (Downloads.Active > 0)
        {
            await DialogHelper.ShowMessageAsync(window, "SnowDownloader",
                "Tem download em andamento. Espere terminar (ou cancele) e clique em \"Atualizar app\".");
            return;
        }

        StatusText = "Baixando atualização…";
        string exe;
        try
        {
            exe = await Updates.SwapExeAsync(remote.Url, (done, total) =>
                StatusText = "Baixando atualização… " + ToolManager.Human(done, total));
        }
        catch (Exception ex)
        {
            StatusText = "A atualização falhou.";
            await DialogHelper.ShowMessageAsync(window, "SnowDownloader",
                "Não consegui atualizar:\n\n" + ex.Message);
            return;
        }

        SaveSettings();
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe)
            {
                WorkingDirectory = Path.GetDirectoryName(exe),
                UseShellExecute = true,
            });
        }
        catch
        {
            await DialogHelper.ShowMessageAsync(window, "SnowDownloader",
                "Atualizei, mas não consegui reabrir sozinho. Abra o programa de novo.");
        }

        window?.Close();
    }

    /// <summary>Atualiza o yt-dlp (botão "Atualizar yt-dlp").</summary>
    public async Task UpdateYtDlpAsync(Window? window)
    {
        if (Downloads.Active > 0)
        {
            await DialogHelper.ShowMessageAsync(window, "SnowDownloader",
                "Espere os downloads terminarem (ou cancele) antes de atualizar.");
            return;
        }

        if (!ToolManager.FileExists(Tools.YtDlp))
        {
            await DialogHelper.ShowMessageAsync(window, "SnowDownloader",
                "O yt-dlp ainda está sendo baixado. Tente em instantes.");
            return;
        }

        StatusText = "Atualizando yt-dlp…";
        var (output, success) = await Updates.UpdateYtDlpAsync();
        var version = Tools.YtDlpVersion();
        if (!success)
        {
            await DialogHelper.ShowMessageAsync(window, "SnowDownloader",
                "Não consegui atualizar:\n\n" + output);
        }
        else
        {
            Settings.LastYtDlpCheck = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            SaveSettings();
            await DialogHelper.ShowMessageAsync(window, "SnowDownloader",
                "yt-dlp está na versão " + version + ".\n\n" + output);
        }

        StatusText = "yt-dlp " + version + " pronto.";
    }

    public void SaveSettings() => SettingsStore.Save(Settings);
}
