using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace SnowDownloader.WinUI.Services;

/// <summary>
/// Diálogos (ContentDialog). No WinUI 3 o XamlRoot é obrigatório; sem janela,
/// o diálogo é ignorado (a mensagem vai para a barra de status por quem chamou).
/// </summary>
public static class DialogHelper
{
    public static async Task ShowMessageAsync(Window? window, string title, string content)
    {
        if (window?.Content is null)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            CloseButtonText = "OK",
            XamlRoot = window.Content.XamlRoot,
        };
        await dialog.ShowAsync();
    }

    /// <summary>Devolve true quando o usuário clicou em Sim.</summary>
    public static async Task<bool> ShowConfirmAsync(Window? window, string title, string content)
    {
        if (window?.Content is null)
        {
            return false;
        }

        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            PrimaryButtonText = "Sim",
            CloseButtonText = "Não",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = window.Content.XamlRoot,
        };
        var result = await dialog.ShowAsync();
        return result == ContentDialogResult.Primary;
    }
}
