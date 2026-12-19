using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using NexusDesktop.Services;
using NexusDesktop.Widgets;

namespace NexusDesktop.ViewModels;

/// <summary>
/// Страница диагностики: реальные состояния музыки, панели задач,
/// горячих клавиш и виджетов + аварийные кнопки восстановления.
/// </summary>
public class DiagnosticsViewModel : ViewModelBase
{
    private readonly DispatcherTimer _timer;

    public DiagnosticsViewModel()
    {
        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _timer.Tick += (_, _) => Refresh();

        RestartMedia = new RelayCommand(() =>
        {
            App.RestartMediaService();
            Refresh();
        });

        RestartOverlay = new RelayCommand(() =>
        {
            App.RestartMiniPlayer();
            Refresh();
        });

        ReregisterHotkeys = new RelayCommand(() =>
        {
            App.RegisterHotkeys();
            Refresh();
        });

        RestoreWidgets = new RelayCommand(() =>
        {
            App.WidgetHost?.RestoreAll();
            App.Widgets?.RepositionAll();
            Refresh();
        });

        ResetInteraction = new RelayCommand(() =>
        {
            WidgetInteraction.ForceEnd();
            Refresh();
        });

        CopyReport = new RelayCommand(CopyReportToClipboard);
        OpenLogs = new RelayCommand(OpenLogsFolder);
    }

    public string Heading => "Диагностика";
    public string Subheading =>
        "Реальные состояния подсистем и аварийное восстановление";
    public string Note =>
        "Отчёт содержит только служебные данные приложения (без заметок " +
        "и файлов пользователя). Журналы хранятся локально и не " +
        "отправляются автоматически.";

    // Секции (обновляются раз в секунду, пока страница открыта)
    public string MusicSection { get; private set; } = "";
    public string TaskbarSection { get; private set; } = "";
    public string HotkeysSection { get; private set; } = "";
    public string WidgetsSection { get; private set; } = "";
    public string LogTail { get; private set; } = "";

    public RelayCommand RestartMedia { get; }
    public RelayCommand RestartOverlay { get; }
    public RelayCommand ReregisterHotkeys { get; }
    public RelayCommand RestoreWidgets { get; }
    public RelayCommand ResetInteraction { get; }
    public RelayCommand CopyReport { get; }
    public RelayCommand OpenLogs { get; }

    public void Attach()
    {
        Refresh();
        _timer.Start();
    }

    public void Detach() => _timer.Stop();

    private void Refresh()
    {
        MusicSection = BuildMusic();
        TaskbarSection = BuildTaskbar();
        HotkeysSection = BuildHotkeys();
        WidgetsSection = BuildWidgets();
        LogTail = string.Join(Environment.NewLine,
            DiagnosticLog.Tail(12));

        OnPropertyChanged(nameof(MusicSection));
        OnPropertyChanged(nameof(TaskbarSection));
        OnPropertyChanged(nameof(HotkeysSection));
        OnPropertyChanged(nameof(WidgetsSection));
        OnPropertyChanged(nameof(LogTail));
    }

    // ------------------------------------------------------------------

    private static string BuildMusic()
    {
        var media = App.Media;
        if (media is null) return "Медиасервис не создан.";

        var d = media.GetDiagnostics();
        var sb = new StringBuilder();
        sb.AppendLine($"Инициализация: {(d.Initialized ? "успешно" : "НЕ УДАЛАСЬ")}" +
                      (d.LastError is null ? "" : $"\nОшибка: {d.LastError}"));
        sb.AppendLine($"Сессий системных плееров: {d.SessionsCount}");
        sb.AppendLine($"Выбранная сессия: " +
                      (d.SelectedAppName is null
                          ? "нет"
                          : $"{d.SelectedAppName} ({d.SelectedAppId})"));
        sb.AppendLine($"Играет: {(d.SelectedIsPlaying ? "да" : "нет (пауза/стоп)")}");
        sb.AppendLine($"Доступность команд: пауза/пуск — " +
                      $"{(d.CanTogglePlayPause ? "да" : "нет")}, " +
                      $"следующий — {(d.CanNext ? "да" : "нет")}, " +
                      $"предыдущий — {(d.CanPrevious ? "да" : "нет")}, " +
                      $"перемотка — {(d.CanSeek ? "да" : "нет")}");
        sb.AppendLine($"Текущая сессия Windows: {d.CurrentSessionAppId ?? "—"}");
        sb.AppendLine($"Закреплённая (не сбрасывается паузой): " +
                      $"{d.AttachedSessionAppId ?? "—"}");
        sb.AppendLine($"Последняя команда: " +
                      (d.LastCommand?.ToString() ?? "не выполнялась"));
        sb.Append($"Сервис запущен: {d.StartedAt:dd.MM.yyyy HH:mm:ss}");
        return sb.ToString();
    }

    private static string BuildTaskbar()
    {
        var sb = new StringBuilder();
        var info = TaskbarService.GetInfo();
        if (info.Valid)
        {
            sb.AppendLine($"Панель задач: найдена, " +
                          $"{info.Width}×{info.Height} px, " +
                          $"x={info.Left} y={info.Top} " +
                          $"(право={info.Right}, низ={info.Bottom})" +
                          $"{(info.AutoHide ? ", автоскрытие" : "")}");
            var dpi = TaskbarService.GetScaleForHwnd(
                TaskbarService.FindTaskbar());
            sb.AppendLine($"DPI панели задач: {Math.Round(dpi * 100)}%");
            if (TaskbarService.IsAutoHideHidden(info))
                sb.AppendLine("Статус: автоскрытие, панель припаркована");
        }
        else
        {
            sb.AppendLine("Панель задач: НЕ НАЙДЕНА");
        }

        var overlay = App.Overlay;
        if (overlay is null)
        {
            sb.Append("Окно мини-плеера: не создавалось");
            return sb.ToString();
        }

        var rect = overlay.LastLayout;
        sb.AppendLine($"Окно мини-плеера: создано" +
                      $"{(overlay.HasWindowHandle ? "" : " (handle нет)")}, " +
                      $"{(overlay.IsVisible ? "ВИДИМО" : "скрыто")}");
        if (rect is not null)
        {
            var v = rect.Value;
            sb.AppendLine($"Позиция (физ px): x={Math.Round(v.X)} " +
                          $"y={Math.Round(v.Y)} " +
                          $"{Math.Round(v.W)}×{Math.Round(v.H)}");
            sb.AppendLine($"Позиция (DIP): x={Math.Round(overlay.Left, 1)} " +
                          $"y={Math.Round(overlay.Top, 1)} " +
                          $"{Math.Round(overlay.Width, 1)}×" +
                          $"{Math.Round(overlay.Height, 1)}");
        }

        sb.AppendLine($"Режим предпросмотра: " +
                      $"{(TaskbarOverlayWindowPreview ? "ВКЛ" : "выкл")}");
        sb.Append($"Причина скрытия/показа: {overlay.LastHideReason}");
        return sb.ToString();
    }

    // Отдельное свойство, чтобы не тянуть Views в статику VM-класса
    // при сериализации — прямая ссылка допустима, сборка одна.
    private static bool TaskbarOverlayWindowPreview =>
        NexusDesktop.Views.TaskbarOverlayWindow.PreviewMode;

    private static string BuildHotkeys()
    {
        var sb = new StringBuilder();
        var statuses = App.Hotkeys?.Statuses;
        if (statuses is null || statuses.Count == 0)
            return "Сочетания ещё не регистрировались (нажмите «Пере" +
                   "регистрировать»).";

        var titles = new System.Collections.Generic.Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var (id, title, _) in
                     App.Settings.Current.Hotkeys.All())
                titles[id] = title;
        }
        catch
        {
            // Настройки недоступны — покажем только id.
        }

        foreach (var s in statuses)
        {
            var title = titles.TryGetValue(s.ActionId, out var t)
                ? t : s.ActionId;
            sb.AppendLine($"{title} ({s.Binding}): {s.StateText}" +
                          (s.Win32Error != 0
                              ? $", код {s.Win32Error}"
                              : ""));
        }

        sb.Append("Комбинации по умолчанию: Ctrl+Alt+E/S/W/M/N");
        return sb.ToString();
    }

    private static string BuildWidgets()
    {
        var sb = new StringBuilder();
        var widgets = App.Widgets;
        if (widgets is null) return "Менеджер виджетов не создан.";

        var windows = widgets.Windows;
        var visible = 0;
        foreach (var w in windows)
            if (w.IsVisible) visible++;

        sb.AppendLine($"Окон виджетов: {windows.Count}, видимо: {visible}");
        sb.AppendLine($"Режим редактирования: {(widgets.EditMode ? "ВКЛ" : "выкл")}, " +
                      $"виджеты показаны: {(widgets.WidgetsVisible ? "да" : "нет")}");

        var state = WidgetInteraction.State switch
        {
            WidgetInteractionState.Dragging => "перетаскивание",
            WidgetInteractionState.Resizing => "изменение размера",
            _ => "нет"
        };
        sb.AppendLine($"Операция мыши: {state}" +
                      (WidgetInteraction.ActiveWidgetName is null
                          ? ""
                          : $" (виджет «{WidgetInteraction.ActiveWidgetName}»)"));
        sb.AppendLine($"Захват мыши: {(WidgetInteraction.MouseCaptured ? "удерживается" : "нет")}");

        var host = App.WidgetHost;
        sb.AppendLine(host is null
            ? "DesktopWidgetHostService: не запущен"
            : "DesktopWidgetHostService: запущен (возврат после Win+D), " +
              $"возвращено окон: {host.RestoredTotal}");

        sb.Append("Слой окон: обычные виджеты — над рабочим столом " +
                  "(за окнами), «поверх всех окон» — по настройке виджета.");
        return sb.ToString();
    }

    // ------------------------------------------------------------------

    private void CopyReportToClipboard()
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== NEXUS Desktop — отчёт диагностики ===");
            sb.AppendLine($"Версия: {App.VersionText}, " +
                          $"{DateTime.Now:dd.MM.yyyy HH:mm:ss}");
            sb.AppendLine();
            sb.AppendLine("--- МУЗЫКА ---");
            sb.AppendLine(MusicSection);
            sb.AppendLine();
            sb.AppendLine("--- ТАСКБАР ---");
            sb.AppendLine(TaskbarSection);
            sb.AppendLine();
            sb.AppendLine("--- ГОРЯЧИЕ ---");
            sb.AppendLine(HotkeysSection);
            sb.AppendLine();
            sb.AppendLine("--- ВИДЖЕТЫ ---");
            sb.AppendLine(WidgetsSection);
            sb.AppendLine();
            sb.AppendLine("--- ЖУРНАЛ (хвост) ---");
            sb.AppendLine(LogTail);

            Clipboard.SetText(sb.ToString());
            App.Toast?.Show("Диагностика", "Отчёт скопирован в буфер обмена.");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Warn("Diagnostics",
                "Копирование отчёта: " + ex.Message);
            App.Toast?.Show("Диагностика",
                "Не удалось скопировать отчёт: " + ex.Message);
        }
    }

    private static void OpenLogsFolder()
    {
        try
        {
            Directory.CreateDirectory(DiagnosticLog.FolderPath);
            Process.Start(new ProcessStartInfo
            {
                FileName = DiagnosticLog.FolderPath,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            DiagnosticLog.Warn("Diagnostics",
                "Открытие папки журналов: " + ex.Message);
        }
    }
}
