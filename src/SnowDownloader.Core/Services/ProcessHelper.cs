using System.Diagnostics;

namespace SnowDownloader.Core.Services;

/// <summary>Ajuda com processos e Explorer, portado de proc_windows.go e shell_windows.go.</summary>
public static class ProcessHelper
{
    /// <summary>Configura um processo para não mostrar janela de console.</summary>
    public static void HideWindow(ProcessStartInfo startInfo)
    {
        startInfo.UseShellExecute = false;
        startInfo.CreateNoWindow = true;
    }

    /// <summary>Mata o processo e todos os filhos (o yt-dlp chama o ffmpeg).</summary>
    public static void KillTree(int pid)
    {
        try
        {
            var kill = new ProcessStartInfo("taskkill", $"/T /F /PID {pid}")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var process = Process.Start(kill);
            process?.WaitForExit();
        }
        catch
        {
            // Ignora: o processo pode já ter terminado.
        }
    }

    /// <summary>Abre o arquivo no programa padrão do Windows (player de vídeo etc.).</summary>
    public static void OpenFile(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer", $"\"{path}\"") { UseShellExecute = true });
        }
        catch
        {
            // Ignora.
        }
    }

    /// <summary>Abre o Explorer já com o arquivo selecionado.</summary>
    public static void ShowInFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch
        {
            // Ignora.
        }
    }

    /// <summary>Abre uma pasta no Explorer.</summary>
    public static void OpenFolder(string dir)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch
        {
            // Ignora.
        }
    }
}
