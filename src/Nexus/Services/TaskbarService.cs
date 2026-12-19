using System;
using System.Windows;
using NexusDesktop.Interop;

namespace NexusDesktop.Services;

public readonly record struct TaskbarInfo(
    int Left, int Top, int Right, int Bottom,
    bool AutoHide, bool Valid)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public bool IsEmpty => !Valid || Width <= 0 || Height <= 0;
}

/// <summary>Locates the Windows taskbar and reports its geometry.</summary>
public static class TaskbarService
{
    public const string TaskbarClass = "Shell_TrayWnd";

    public static IntPtr FindTaskbar() =>
        Native.FindWindow(TaskbarClass, null);

    public static TaskbarInfo GetInfo()
    {
        var hwnd = FindTaskbar();
        if (hwnd == IntPtr.Zero)
            return new TaskbarInfo(0, 0, 0, 0, false, false);

        var data = new Native.APPBARDATA
        {
            cbSize = (uint)System.Runtime.InteropServices
                .Marshal.SizeOf<Native.APPBARDATA>(),
            hWnd = hwnd
        };

        Native.SHAppBarMessage(Native.ABM_GETTASKBARPOS, ref data);

        bool autoHide = false;
        var state = new Native.APPBARDATA
        {
            cbSize = data.cbSize,
            hWnd = hwnd
        };
        if (Native.SHAppBarMessage(Native.ABM_GETSTATE, ref state) != 0)
            autoHide = (state.lParam & (int)Native.ABS_AUTOHIDE) != 0;

        return new TaskbarInfo(
            data.rc.Left, data.rc.Top, data.rc.Right, data.rc.Bottom,
            autoHide, true);
    }

    /// <summary>Left edge of the system tray area (best effort).</summary>
    public static int? GetTrayLeft()
    {
        var taskbar = FindTaskbar();
        if (taskbar == IntPtr.Zero) return null;

        var tray = Native.FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        if (tray == IntPtr.Zero) return null;
        if (!Native.GetWindowRect(tray, out var rect)) return null;

        return rect.Left;
    }

    /// <summary>True when an auto-hidden taskbar is currently parked offscreen.</summary>
    public static bool IsAutoHideHidden(TaskbarInfo info)
    {
        if (!info.AutoHide || !info.Valid) return false;

        var area = Native.WorkAreaRect();
        if (area is null) return false;

        var work = area.Value;
        // Parked position: the bar sits below the work area (or above it
        // for top-docked bars), leaving only a couple of pixels visible.
        if (info.Top >= work.Bottom - 4) return true;
        if (info.Bottom <= work.Top + 4) return true;
        return false;
    }

    /// <summary>
    /// Converts a physical-pixel rect into WPF DIPs for the monitor that
    /// contains the given window (taskbar-aware DPI).
    /// </summary>
    public static double GetScaleForHwnd(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return 1.0;
        try
        {
            uint dpi = Native.GetDpiForWindow(hwnd);
            return dpi == 0 ? 1.0 : dpi / 96.0;
        }
        catch
        {
            return 1.0;
        }
    }

    /// <summary>
    /// Computes mini-player placement in physical pixels from DIP-based
    /// settings, keeping it inside the free taskbar area (never over the
    /// system tray). Returns null when there is not enough room.
    /// </summary>
    public static (double X, double Y, double W, double H)? LayoutMiniPlayer(
        TaskbarInfo taskbar, int? trayLeft,
        double offsetX, double offsetY, double width, double height,
        double dpiScale, bool compact)
    {
        if (taskbar.IsEmpty) return null;

        double scale = dpiScale <= 0 ? 1.0 : dpiScale;

        // Settings are in DIPs; taskbar geometry is physical pixels.
        double w = width * scale;
        double h = Math.Min(height * scale, taskbar.Height);

        double rightLimit = taskbar.Right - 8;
        if (trayLeft is int tl && tl > taskbar.Left)
            rightLimit = Math.Min(rightLimit, tl - 8);

        double leftLimit = taskbar.Left;
        double available = rightLimit - leftLimit;
        if (available < 100) return null;

        if (w > available)
        {
            if (!compact) return null;
            w = available;
        }

        double x = taskbar.Left + offsetX * scale;
        if (x < leftLimit)
            x = leftLimit;
        if (x + w > rightLimit)
            x = rightLimit - w;
        if (x < leftLimit)
            return null;

        double y = taskbar.Top + (taskbar.Height - h) / 2 +
                   offsetY * scale;

        return (x, y, w, h);
    }

    public static Rect ToRect((double X, double Y, double W, double H) v) =>
        new(v.X, v.Y, v.W, v.H);
}
