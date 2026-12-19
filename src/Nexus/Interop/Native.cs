using System;
using System.Runtime.InteropServices;

namespace NexusDesktop.Interop;

internal static class Native
{
    public const int GWL_EXSTYLE = -20;
    public const int GWL_STYLE = -16;

    public const long WS_EX_TOPMOST = 0x00000008;
    public const long WS_EX_TRANSPARENT = 0x00000020;
    public const long WS_EX_TOOLWINDOW = 0x00000080;
    public const long WS_EX_NOACTIVATE = 0x08000000;
    public const long WS_EX_LAYERED = 0x00080000;

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_SHOWWINDOW = 0x0040;
    public const uint SWP_HIDEWINDOW = 0x0080;

    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public static readonly IntPtr HWND_NOTOPMOST = new(-2);
    public static readonly IntPtr HWND_BOTTOM = new(1);

    public const uint GA_ROOT = 2;

    public const int WM_HOTKEY = 0x0312;
    public const int WM_NCHITTEST = 0x0084;
    public const int WM_MOUSEACTIVATE = 0x0021;
    public const int WM_LBUTTONDOWN = 0x0201;
    public const uint MA_NOACTIVATE = 3;

    public const int HTTRANSPARENT = -1;
    public const int HTCLIENT = 1;

    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_WIN = 0x0008;
    public const uint MOD_NOREPEAT = 0x4000;

    // AppBar / taskbar
    public const uint ABM_GETSTATE = 0x00000000;
    public const uint ABM_GETTASKBARPOS = 0x00000005;
    public const uint ABS_AUTOHIDE = 0x0000001;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct APPBARDATA
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public RECT rc;
        public int lParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter,
        string? className, string? windowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr hwnd,
        [MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder lpClassName,
        int maxCount);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter,
        int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern bool GetClientRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    public static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    public static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    public static long GetExStyle(IntPtr hwnd) =>
        GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();

    public static void SetExStyle(IntPtr hwnd, long style) =>
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(style));

    public static void AddExStyle(IntPtr hwnd, long style) =>
        SetExStyle(hwnd, GetExStyle(hwnd) | style);

    public static void RemoveExStyle(IntPtr hwnd, long style) =>
        SetExStyle(hwnd, GetExStyle(hwnd) & ~style);

    [DllImport("user32.dll")]
    public static extern bool IsZoomed(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hwnd, int cmdShow);

    public const int SW_MINIMIZE = 6;
    public const int SW_RESTORE = 9;
    public const int SW_SHOWNOACTIVATE = 4;

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr hwnd);

    /// <summary>Класс окна строкой (пустая строка при ошибке).</summary>
    public static string GetWindowClassName(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return "";
        var sb = new System.Text.StringBuilder(256);
        return GetClassName(hwnd, sb, sb.Capacity) == 0
            ? ""
            : sb.ToString();
    }

    [DllImport("user32.dll")]
    public static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    public const uint MONITOR_DEFAULTTONEAREST = 2;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern uint RegisterWindowMessage(string message);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr hwnd, int id,
        uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    [DllImport("shell32.dll")]
    public static extern uint SHAppBarMessage(uint message, ref APPBARDATA data);

    [DllImport("shcore.dll")]
    public static extern int GetDpiForMonitor(IntPtr monitor, int dpiType,
        out uint dpiX, out uint dpiY);

    public const int MDT_EFFECTIVE_DPI = 0;

    public static RECT? WorkAreaRect()
    {
        var rect = new RECT();
        return SystemParametersInfo(0x0030 /*SPI_GETWORKAREA*/, 0, ref rect, 0)
            ? rect : null;
    }

    [DllImport("user32.dll")]
    public static extern bool SystemParametersInfo(uint action, uint param,
        ref RECT rect, uint winIni);

    /// <summary>
    /// Places a widget window directly above the desktop shell windows
    /// (Progman / WorkerW) so normal application windows stay on top,
    /// while widgets remain above the wallpaper and desktop icons.
    /// </summary>
    public static void PlaceAboveDesktop(IntPtr hwnd)
    {
        IntPtr desktop = IntPtr.Zero;

        for (IntPtr w = GetWindow(IntPtr.Zero, 0x0000 /*GW_HWNDFIRST*/);
             w != IntPtr.Zero;
             w = GetWindow(w, 2 /*GW_HWNDNEXT*/))
        {
            if (!IsWindowVisible(w)) continue;

            var sb = new System.Text.StringBuilder(256);
            if (GetClassName(w, sb, sb.Capacity) == 0) continue;
            var cls = sb.ToString();

            if (cls is "Progman" or "WorkerW")
                desktop = w; // last one encountered = highest in z-order
        }

        if (desktop != IntPtr.Zero)
        {
            SetWindowPos(hwnd, desktop, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
        else
        {
            SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
    }

    /// <summary>True when a foreground window covers the whole monitor
    /// (typical fullscreen game or video).</summary>
    public static bool IsForegroundFullscreen()
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;

        var sb = new System.Text.StringBuilder(256);
        GetClassName(fg, sb, sb.Capacity);
        var cls = sb.ToString();
        if (cls is "Shell_TrayWnd" or "Progman" or "WorkerW" or
            "Windows.UI.Core.CoreWindow" or "NotifyIconOverflowWindow")
            return false;

        if (!GetWindowRect(fg, out var rect)) return false;

        var monitor = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero) return false;

        var w = rect.Width;
        var h = rect.Height;
        if (w <= 0 || h <= 0) return false;

        // Fullscreen = no caption bar and covers the whole monitor.
        var style = GetWindowLongPtr(fg, GWL_STYLE).ToInt64();
        const long wsCaption = 0x00C00000; // WS_CAPTION
        bool hasCaption = (style & wsCaption) == wsCaption;

        var monitorRect = MonitorRect(fg);
        if (monitorRect is null) return false;

        var m = monitorRect.Value;
        bool covers = rect.Left <= m.Left + 2 && rect.Top <= m.Top + 2 &&
                      rect.Right >= m.Right - 2 && rect.Bottom >= m.Bottom - 2;

        return covers && !hasCaption;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MONITORINFO
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern bool GetMonitorInfo(IntPtr monitor,
        ref MONITORINFO info);

    public static RECT? MonitorRect(IntPtr hwnd)
    {
        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero) return null;

        var info = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return null;
        return info.rcMonitor;
    }

    public static RECT? PrimaryMonitorRect()
    {
        var monitor = MonitorFromWindow(IntPtr.Zero, 0x00000001 /*PRIMARY*/);
        if (monitor == IntPtr.Zero) return null;

        var info = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return null;
        return info.rcMonitor;
    }
}
