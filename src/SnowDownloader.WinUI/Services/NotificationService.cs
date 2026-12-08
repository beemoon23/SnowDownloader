using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;

namespace SnowDownloader.WinUI.Services;

/// <summary>
/// Balões/notificações do Windows ao concluir ou falhar um download/conversão.
/// Em app desempacotado o registro pode não estar disponível — nesse caso a
/// notificação é ignorada silenciosamente (a barra de status sempre mostra).
/// </summary>
public static class NotificationService
{
    private static bool _registered;
    private static bool _registrationAttempted;

    public static void TryRegister()
    {
        if (_registrationAttempted)
        {
            return;
        }

        _registrationAttempted = true;
        try
        {
            AppNotificationManager.Default.Register();
            _registered = true;
        }
        catch
        {
            _registered = false;
        }
    }

    public static void Show(string title, string message, bool isError)
    {
        if (!_registered)
        {
            return;
        }

        try
        {
            var notification = new AppNotificationBuilder()
                .AddText(title)
                .AddText(message)
                .BuildNotification();
            _ = isError;
            AppNotificationManager.Default.Show(notification);
        }
        catch
        {
            // Ignora: nem todo ambiente desempacotado aceita notificações.
        }
    }
}
