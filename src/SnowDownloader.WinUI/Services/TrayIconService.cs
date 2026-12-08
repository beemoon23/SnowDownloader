using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Windows.UI.Popups;

namespace SnowDownloader.WinUI.Services;

/// <summary>
/// Ícone da bandeja (perto do relógio) via Win32 Shell_NotifyIcon.
/// Sem dependências externas: usa o snow.ico que vai junto do .exe.
/// Clique esquerdo restaura a janela; clique direito abre o menu (Abrir / Sair).
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private const int WM_APP = 0x8000;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_USER_TRAY = WM_APP + 1;
    private const int GWL_WNDPROC = -4;
    private const uint SW_RESTORE = 9;

    private const uint NIF_MESSAGE = 0x00000001;
    private const uint NIF_ICON = 0x00000002;
    private const uint NIF_TIP = 0x00000004;
    private const uint NIM_ADD = 0x00000000;
    private const uint NIM_DELETE = 0x00000002;
    private const uint IMAGE_ICON = 1;
    private const uint LR_LOADFROMFILE = 0x00000010;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint CbSize;
        public IntPtr HWnd;
        public uint UId;
        public uint UFlags;
        public uint UCallbackMessage;
        public IntPtr HIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string SzTip;
        public uint DwState;
        public uint DwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string SzInfo;
        public uint UTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string SzInfoTitle;
        public uint DwInfoFlags;
        public Guid GuidItem;
        public IntPtr HBalloonIcon;
    }

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NotifyIconData lpData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImageW(IntPtr hInst, string name, uint type, int cx, int cy, uint fuLoad);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    // SetWindowLongPtr só existe no user32 de 64 bits; no x86 (o csproj
    // lista win-x86 em RuntimeIdentifiers) o export é SetWindowLong.
    // Chamar SetWindowLongPtr num build x86 quebra o app ao abrir.
    [DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
    private static extern IntPtr SetWindowLong(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    private static IntPtr SetWndProc(IntPtr hWnd, IntPtr proc) =>
        IntPtr.Size == 8
            ? SetWindowLongPtr(hWnd, GWL_WNDPROC, proc)
            : SetWindowLong(hWnd, GWL_WNDPROC, proc);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CallWindowProc(IntPtr lpPrevWndFunc, IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ShowWindow(IntPtr hWnd, uint nCmdShow);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    private readonly Window _window;
    private readonly IntPtr _hwnd;
    private readonly WndProcDelegate _wndProc;
    private readonly IntPtr _originalWndProc;
    private readonly IntPtr _iconHandle;
    private bool _added;
    private bool _disposed;

    public event Action? RestoreRequested;
    public event Action? ExitRequested;

    public TrayIconService(Window window, string iconPath)
    {
        _window = window;
        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        _wndProc = WndProc;

        _iconHandle = File.Exists(iconPath)
            ? LoadImageW(IntPtr.Zero, iconPath, IMAGE_ICON, 0, 0, LR_LOADFROMFILE)
            : IntPtr.Zero;

        // Subclassifica a janela para receber os cliques no ícone da bandeja.
        var procPtr = Marshal.GetFunctionPointerForDelegate(_wndProc);
        _originalWndProc = SetWndProc(_hwnd, procPtr);

        var data = new NotifyIconData
        {
            CbSize = (uint)Marshal.SizeOf<NotifyIconData>(),
            HWnd = _hwnd,
            UId = 1,
            UFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            UCallbackMessage = WM_USER_TRAY,
            HIcon = _iconHandle,
            SzTip = "SnowDownloader",
        };
        _added = Shell_NotifyIconW(NIM_ADD, ref data);
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_USER_TRAY)
        {
            var mouseMsg = (uint)lParam.ToInt64() & 0xFFFF;
            if (mouseMsg == WM_LBUTTONUP)
            {
                RestoreRequested?.Invoke();
            }
            else if (mouseMsg == WM_RBUTTONUP)
            {
                _ = ShowContextMenuAsync();
            }

            return IntPtr.Zero;
        }

        return CallWindowProc(_originalWndProc, hWnd, msg, wParam, lParam);
    }

    private async Task ShowContextMenuAsync()
    {
        var menu = new PopupMenu();
        menu.Commands.Add(new UICommand("Abrir o SnowDownloader", _ => RestoreRequested?.Invoke()));
        menu.Commands.Add(new UICommand("Sair", _ => ExitRequested?.Invoke()));
        if (GetCursorPos(out var point))
        {
            try
            {
                await menu.ShowAsync(new Windows.Foundation.Point(point.X, point.Y));
            }
            catch
            {
                // Ignora falhas ao mostrar o menu.
            }
        }
    }

    public void Restore()
    {
        _window.AppWindow.Show();
        ShowWindow(_hwnd, SW_RESTORE);
        SetForegroundWindow(_hwnd);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_added)
        {
            var data = new NotifyIconData
            {
                CbSize = (uint)Marshal.SizeOf<NotifyIconData>(),
                HWnd = _hwnd,
                UId = 1,
            };
            Shell_NotifyIconW(NIM_DELETE, ref data);
        }

        if (_iconHandle != IntPtr.Zero)
        {
            DestroyIcon(_iconHandle);
        }

        if (_originalWndProc != IntPtr.Zero)
        {
            SetWndProc(_hwnd, _originalWndProc);
        }
    }
}
