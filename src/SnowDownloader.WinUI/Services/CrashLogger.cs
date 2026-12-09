using System.Text;

namespace SnowDownloader.WinUI.Services;

/// <summary>
/// Log de crash em %LOCALAPPDATA%\SnowDownloader\crash.log.
/// Quando o app fecha sem mostrar nada, é esse arquivo que diz o motivo:
/// o Windows só registra APPCRASH no Visualizador de Eventos, sem a
/// mensagem da exceção. Nunca joga exceção — escrever o log não pode
/// ser o motivo de outro crash.
/// </summary>
public static class CrashLogger
{
    public static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SnowDownloader", "crash.log");

    public static void Write(Exception ex, string context)
    {
        try
        {
            var dir = Path.GetDirectoryName(LogPath)!;
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            sb.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}");
            var current = ex;
            while (current is not null)
            {
                sb.AppendLine($"{current.GetType().FullName} (0x{current.HResult:X8}): {current.Message}");
                sb.AppendLine(current.StackTrace);
                current = current.InnerException;
            }

            sb.AppendLine("---");
            File.AppendAllText(LogPath, sb.ToString());
        }
        catch
        {
            // Ignora: o log não pode derrubar o app.
        }
    }
}
