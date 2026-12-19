using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using NexusDesktop.Interop;
using NexusDesktop.Services;

namespace NexusDesktop.Widgets;

/// <summary>
/// Виджеты — часть рабочего стола: лежат за обычными окнами поверх
/// обоев/Wallpaper Engine. После Win+D / «показать стол» Windows
/// сворачивает и окна виджетов — этот сервис возвращает их на рабочий
/// стол, когда foreground снова Progman/WorkerW.
/// Изолирует shell-контракты (Progman/WorkerW/SHELLDLL_DefView),
/// не использует Topmost на все окна, не перехватывает Win+D и не
/// трогает файлы Explorer/Wallpaper Engine.
/// </summary>
public sealed class DesktopWidgetHostService : IDisposable
{
    private readonly WidgetManager _manager;
    private readonly DispatcherTimer _timer;
    private bool _trayPresent;
    private bool _disposed;
    private int _restoredTotal;

    public DesktopWidgetHostService(WidgetManager manager)
    {
        _manager = manager;
        _trayPresent = TaskbarService.FindTaskbar() != IntPtr.Zero;

        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(750)
        };
        _timer.Tick += OnTick;
        _timer.Start();

        DiagnosticLog.Info("Widgets",
            "DesktopWidgetHostService запущен (проверка каждые 750 мс)");
    }

    /// <summary>Сколько виджетов было возвращено за всё время.</summary>
    public int RestoredTotal => _restoredTotal;

    private void OnTick(object? sender, EventArgs e)
    {
        if (_disposed) return;

        try
        {
            // 1. Панель задач появилась (перезапуск Explorer'а) —
            //    переразмещаем виджеты над новым рабочим столом.
            var tray = TaskbarService.FindTaskbar() != IntPtr.Zero;
            if (tray != _trayPresent)
            {
                _trayPresent = tray;
                DiagnosticLog.Info("Widgets", tray
                    ? "Панель задач найдена — переразмещение виджетов"
                    : "Панель задач потеряна (перезапуск Explorer?)");
                if (tray) PlaceAll();
            }

            if (!tray) return;

            // 2. Рабочий стол показан (Win+D, Win+M, «показать стол») —
            //    свёрнутые виджеты возвращаем.
            var fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero) return;

            var cls = Native.GetWindowClassName(fg);
            if (cls != "Progman" && cls != "WorkerW") return;

            foreach (var window in _manager.Windows)
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) continue;
                if (!Native.IsIconic(hwnd)) continue;

                Native.ShowWindow(hwnd, Native.SW_SHOWNOACTIVATE);
                window.PlaceZOrder();

                _restoredTotal++;
                DiagnosticLog.Info("Widgets",
                    $"Виджет «{window.Instance.Name}» возвращён на " +
                    "рабочий стол после свёртывания");
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error("Widgets",
                "Сбой DesktopWidgetHostService", ex);
        }
    }

    /// <summary>
    /// Показать все виджеты и переразместить (аварийная кнопка
    /// диагностики / после рестарта).
    /// </summary>
    public void RestoreAll()
    {
        if (_disposed) return;

        try
        {
            var shown = 0;
            foreach (var window in _manager.Windows)
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) continue;

                if (Native.IsIconic(hwnd))
                {
                    Native.ShowWindow(hwnd, Native.SW_SHOWNOACTIVATE);
                    shown++;
                }

                window.PlaceZOrder();
            }

            _restoredTotal += shown;
            DiagnosticLog.Info("Widgets",
                $"Восстановление расположения: показано {shown}, " +
                $"всего окон {_manager.Windows.Count}");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error("Widgets",
                "Сбой восстановления виджетов", ex);
        }
    }

    /// <summary>Переразместить все виджеты (без показа).</summary>
    public void PlaceAll()
    {
        try
        {
            foreach (var window in _manager.Windows)
                window.PlaceZOrder();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Warn("Widgets",
                "Переразмещение: " + ex.Message);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _timer.Tick -= OnTick;
        DiagnosticLog.Info("Widgets", "DesktopWidgetHostService остановлен");
    }
}
