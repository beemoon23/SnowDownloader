using Microsoft.UI.Xaml;
using Windows.Storage.Pickers;

namespace SnowDownloader.WinUI.Services;

/// <summary>
/// Seletores de arquivo/pasta. Em apps desempacotados é obrigatório associar
/// o seletor à janela com InitializeWithWindow — sem isso ele falha.
/// </summary>
public static class PickerHelper
{
    private static IntPtr WindowHandle(Window? window) =>
        window is null ? IntPtr.Zero : WinRT.Interop.WindowNative.GetWindowHandle(window);

    private static void AttachToWindow(object picker, Window? window)
    {
        var hwnd = WindowHandle(window);
        if (hwnd != IntPtr.Zero)
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
        }
    }

    /// <summary>Seletor de pasta. Devolve null quando o usuário cancela.</summary>
    public static async Task<string?> PickFolderAsync(Window? window, string title, string? suggestedPath = null)
    {
        if (window is null)
        {
            return null;
        }

        var picker = new FolderPicker
        {
            SuggestedStartLocation = PickerLocationId.VideosLibrary,
            CommitButtonText = "Escolher pasta",
        };
        picker.FileTypeFilter.Add("*");
        AttachToWindow(picker, window);
        var folder = await picker.PickSingleFolderAsync();
        _ = title;
        _ = suggestedPath;
        return folder?.Path;
    }

    /// <summary>Seletor de arquivos de mídia (vários). Devolve null quando cancela.</summary>
    public static async Task<IReadOnlyList<string>?> PickMediaFilesAsync(Window? window)
    {
        if (window is null)
        {
            return null;
        }

        var picker = new FileOpenPicker
        {
            ViewMode = PickerViewMode.List,
            SuggestedStartLocation = PickerLocationId.VideosLibrary,
        };
        picker.FileTypeFilter.Add(".mp4");
        picker.FileTypeFilter.Add(".mkv");
        picker.FileTypeFilter.Add(".mov");
        picker.FileTypeFilter.Add(".avi");
        picker.FileTypeFilter.Add(".webm");
        picker.FileTypeFilter.Add(".flv");
        picker.FileTypeFilter.Add(".wmv");
        picker.FileTypeFilter.Add(".m4v");
        picker.FileTypeFilter.Add(".3gp");
        picker.FileTypeFilter.Add(".ts");
        picker.FileTypeFilter.Add(".mpg");
        picker.FileTypeFilter.Add(".mpeg");
        picker.FileTypeFilter.Add(".mp3");
        picker.FileTypeFilter.Add(".m4a");
        picker.FileTypeFilter.Add(".wav");
        picker.FileTypeFilter.Add(".flac");
        picker.FileTypeFilter.Add(".ogg");
        picker.FileTypeFilter.Add(".opus");
        picker.FileTypeFilter.Add(".aac");
        picker.FileTypeFilter.Add(".wma");
        picker.FileTypeFilter.Add("*");
        AttachToWindow(picker, window);
        var files = await picker.PickMultipleFilesAsync();
        return files?.Select(f => f.Path).ToList();
    }
}
