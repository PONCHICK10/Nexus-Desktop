using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using NexusDesktop.Interop;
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
        OpenSettingsFolder = new RelayCommand(OpenSettingsFolderCore);
        ExportReport = new RelayCommand(ExportReportToFile);
        RestoreConfig = new RelayCommand(RestoreConfigCore);
        ToggleClickTest = new RelayCommand(ToggleClickTestCore);
        LaunchWithoutWidgets = new RelayCommand(LaunchWithoutWidgetsCore);
        ToggleGpu = new RelayCommand(() => SetMonitorFlag(
            s => s.GpuEnabled = !s.GpuEnabled, "GPU"));
        ToggleTemperature = new RelayCommand(() => SetMonitorFlag(
            s => s.TemperatureEnabled = !s.TemperatureEnabled,
            "температуры"));
        DisableSelectedWidget = new RelayCommand(DisableSelectedWidgetCore);
    }

    // ------------------------------------------------------------------
    // 0.2.2 П6: запуск, системный мониторинг, действия диагностики
    // ------------------------------------------------------------------

    public string StartupSection { get; private set; } = "";
    public string SystemMonitorSection { get; private set; } = "";

    public RelayCommand OpenSettingsFolder { get; }
    public RelayCommand ExportReport { get; }
    public RelayCommand RestoreConfig { get; }
    public RelayCommand ToggleClickTest { get; }
    public RelayCommand LaunchWithoutWidgets { get; }
    public RelayCommand ToggleGpu { get; }
    public RelayCommand ToggleTemperature { get; }
    public RelayCommand DisableSelectedWidget { get; }

    /// <summary>Подпись кнопки GPU с учётом состояния.</summary>
    public string GpuButtonText =>
        App.Settings?.Current.SystemMonitor.GpuEnabled == true
            ? "Отключить GPU-мониторинг"
            : "Включить GPU-мониторинг";

    public string TemperatureButtonText =>
        App.Settings?.Current.SystemMonitor.TemperatureEnabled == true
            ? "Отключить температуры"
            : "Включить температуры";

    public string ClickTestButtonText =>
        NexusDesktop.Views.TaskbarOverlayWindow.ClickTestMode
            ? "Выключить тест кликабельности"
            : "Проверить кликабельность мини-плеера";

    /// <summary>Виджеты для отключения в диагностике.</summary>
    public sealed record WidgetChoice(string Id, string Title);

    public IReadOnlyList<WidgetChoice> WidgetsToDisable { get; private set; }
        = Array.Empty<WidgetChoice>();

    private WidgetChoice? _selectedWidgetToDisable;

    public WidgetChoice? SelectedWidgetToDisable
    {
        get => _selectedWidgetToDisable;
        set
        {
            _selectedWidgetToDisable = value;
            OnPropertyChanged(nameof(SelectedWidgetToDisable));
        }
    }

    private static string BuildStartup()
    {
        var sb = new StringBuilder();
        var report = StartupTracker.LoadReport();

        sb.AppendLine($"Версия: {App.VersionText} " +
                      $"(запуск {report.StartedAt:dd.MM.yyyy HH:mm:ss})");
        sb.AppendLine(report.InProgress
            ? "Статус: запуск НЕ ЗАВЕРШЁН (крэш или зависание)"
            : "Статус: последний запуск завершён успешно");
        sb.AppendLine("Этап последнего запуска: " +
                      (string.IsNullOrEmpty(report.Stage)
                          ? "неизвестен" : report.Stage));
        sb.AppendLine("Последний виджет: " +
                      (string.IsNullOrWhiteSpace(report.WidgetName)
                          ? "—"
                          : $"{report.WidgetName} ({report.WidgetId})"));
        sb.AppendLine("Последняя ошибка: " +
                      (string.IsNullOrEmpty(report.Error)
                          ? "не записана" : report.Error));
        sb.AppendLine("Последний успешный старт: " +
                      (report.LastSuccessAt is null
                          ? "нет данных"
                          : report.LastSuccessAt.Value
                              .ToString("dd.MM.yyyy HH:mm:ss")));
        sb.Append($"Журнал: {DiagnosticLog.FilePath}");
        return sb.ToString();
    }

    private static string BuildSystemMonitor()
    {
        var monitor = App.SystemMonitor;
        if (monitor is null)
        {
            return "Сервис мониторинга не создан в этом процессе.\n" +
                   "Состояния основного процесса смотрите в его журнале " +
                   DiagnosticLog.FilePath;
        }

        var sb = new StringBuilder();
        var s = monitor.Current;

        sb.AppendLine("Интервал: " +
                      $"{monitor.Settings.IntervalMs} мс, " +
                      $"подписчиков: {monitor.SubscriberCount}");
        sb.AppendLine("Последнее получение CPU: " +
                      (monitor.LastCpuAt is null
                          ? "ещё не было"
                          : monitor.LastCpuAt.Value
                              .ToString("HH:mm:ss.fff")));
        sb.AppendLine("Последнее получение RAM: " +
                      (monitor.LastRamAt is null
                          ? "ещё не было"
                          : monitor.LastRamAt.Value
                              .ToString("HH:mm:ss.fff")));
        sb.AppendLine(s.Loading
            ? "Состояние: идёт первичный сбор (Загрузка)"
            : $"CPU: {s.CpuPercent:0}%, " +
              $"RAM: {s.RamPercent:0}% " +
              $"({s.UsedRam / (1024.0 * 1024 * 1024):0.0} из " +
              $"{s.TotalRam / (1024.0 * 1024 * 1024):0} ГБ)");
        sb.AppendLine($"GPU: {StateText(s.GpuState)}" +
                      (s.GpuPercent is null
                          ? ""
                          : $", {s.GpuPercent:0}%"));
        sb.AppendLine($"Температура: {StateText(s.TempState)}" +
                      (s.TemperatureC is null
                          ? ""
                          : $", {s.TemperatureC:0}°C"));
        sb.AppendLine($"Диск: {StateText(s.DiskState)}" +
                      (s.DiskFreePercent is null
                          ? ""
                          : $", свободно {s.DiskFreePercent:0}%"));
        sb.AppendLine($"Сеть: {StateText(s.NetState)}, " +
                      $"↓ {NetworkMonitorService.FormatSpeed(s.DownBps)}, " +
                      $"↑ {NetworkMonitorService.FormatSpeed(s.UpBps)}");
        sb.Append("Последняя ошибка провайдера: " +
                  (string.IsNullOrEmpty(s.LastProviderError)
                      ? "нет" : s.LastProviderError));
        return sb.ToString();

        static string StateText(MetricState state) => state switch
        {
            MetricState.Ok => "ок",
            MetricState.Loading => "загрузка",
            MetricState.Disabled => "отключён",
            _ => "Недоступно"
        };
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
        StartupSection = BuildStartup();
        SystemMonitorSection = BuildSystemMonitor();
        LogTail = string.Join(Environment.NewLine,
            DiagnosticLog.Tail(12));
        RefreshWidgetChoices();

        OnPropertyChanged(nameof(MusicSection));
        OnPropertyChanged(nameof(TaskbarSection));
        OnPropertyChanged(nameof(HotkeysSection));
        OnPropertyChanged(nameof(WidgetsSection));
        OnPropertyChanged(nameof(StartupSection));
        OnPropertyChanged(nameof(SystemMonitorSection));
        OnPropertyChanged(nameof(LogTail));
        OnPropertyChanged(nameof(GpuButtonText));
        OnPropertyChanged(nameof(TemperatureButtonText));
        OnPropertyChanged(nameof(ClickTestButtonText));
    }

    /// <summary>Список виджетов для отключения (без сброса выбора).</summary>
    private void RefreshWidgetChoices()
    {
        var choices = new List<WidgetChoice>();
        var settings = App.Settings?.Current;
        if (settings is not null)
        {
            foreach (var w in settings.Widgets)
            {
                choices.Add(new WidgetChoice(w.Id,
                    $"{w.Name} · {w.TypeTitle}" +
                    (w.Disabled ? " · отключён" : "")));
            }
        }

        var selectedId = SelectedWidgetToDisable?.Id;
        WidgetsToDisable = choices;

        // Не переприсваиваем без изменения — иначе каждый тик (1 с)
        // будет закрывать открытый ComboBox.
        var target =
            choices.FirstOrDefault(c => c.Id == selectedId)
            ?? choices.FirstOrDefault();
        if (!Equals(SelectedWidgetToDisable, target))
            SelectedWidgetToDisable = target;

        OnPropertyChanged(nameof(WidgetsToDisable));
    }

    private static void SetMonitorFlag(
        Action<NexusDesktop.Models.SystemMonitorSettings> apply,
        string name)
    {
        var settings = App.Settings?.Current.SystemMonitor;
        if (settings is null) return;

        apply(settings);
        App.Settings?.Save();
        // Сервис перечитает флаги и перезапустит сбор.
        App.SystemMonitor?.Configure(settings);

        DiagnosticLog.Info("Diagnostics",
            $"Мониторинг ({name}) обновлён из диагностики");
        App.Toast?.Show("Диагностика",
            $"Мониторинг ({name}) обновлён.");
    }

    private void LaunchWithoutWidgetsCore()
    {
        if (App.Widgets is not null)
        {
            // Основной процесс: просто скрываем виджеты сейчас.
            App.Widgets.SetVisibleAll(false);
            App.Settings.Current.WidgetsVisible = false;
            App.Settings.Save();
            App.Toast?.Show("Диагностика",
                "Виджеты отключены до следующего запуска.");
            DiagnosticLog.Info("Diagnostics",
                "Виджеты выключены из диагностики");
            Refresh();
            return;
        }

        // Отдельный процесс диагностики: запускаем без виджетов.
        App.SpawnInstance("--disable-widgets");
    }

    private void ToggleClickTestCore()
    {
        if (App.Overlay is null)
        {
            App.RestartMiniPlayer();
        }

        var next =
            !NexusDesktop.Views.TaskbarOverlayWindow.ClickTestMode;
        NexusDesktop.Views.TaskbarOverlayWindow.SetClickTestMode(next);
        App.Toast?.Show("Диагностика", next
            ? "Тест кликабельности включён: границы и счётчики активны."
            : "Тест кликабельности выключен.");
        Refresh();
    }

    private void RestoreConfigCore()
    {
        if (App.RecoveryRestoreSettings())
        {
            App.Toast?.Show("Диагностика",
                "Конфигурация восстановлена из резервной копии.");
            Refresh();
        }
    }

    private void DisableSelectedWidgetCore()
    {
        var choice = SelectedWidgetToDisable;
        if (choice is null)
        {
            App.Toast?.Show("Диагностика",
                "Выберите виджет в списке.");
            return;
        }

        if (App.Widgets is not null)
        {
            // В основном процессе: окно закрывается, запись
            // остаётся в настройках с Disabled=true.
            App.Widgets.DisableInstance(choice.Id);
            App.Toast?.Show("Диагностика",
                "Виджет отключён (остаётся в настройках).");
        }
        else
        {
            // Отдельный процесс: правим настройки напрямую;
            // применится при следующем запуске.
            var instance = App.Settings.Current.Widgets
                .FirstOrDefault(w => w.Id == choice.Id);
            if (instance is null) return;
            instance.Disabled = true;
            App.Settings.SaveNow();
            DiagnosticLog.Info("Diagnostics",
                $"Виджет '{instance.Name}' отключён из диагностики");
            App.Toast?.Show("Диагностика",
                "Виджет отключён; применится при следующем запуске.");
        }

        Refresh();
    }

    private static void OpenSettingsFolderCore()
    {
        try
        {
            var folder = App.Settings?.Folder;
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            DiagnosticLog.Warn("Diagnostics",
                "Открытие папки настроек: " + ex.Message);
        }
    }

    private void ExportReportToFile()
    {
        try
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Текстовый отчёт (*.txt)|*.txt",
                FileName = $"nexus-diagnostics-" +
                           $"{DateTime.Now:yyyyMMdd-HHmmss}.txt"
            };
            if (dialog.ShowDialog() != true) return;

            File.WriteAllText(dialog.FileName, BuildReport(),
                Encoding.UTF8);
            App.Toast?.Show("Диагностика",
                "Отчёт экспортирован: " + dialog.FileName);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Warn("Diagnostics",
                "Экспорт отчёта: " + ex.Message);
            App.Toast?.Show("Диагностика",
                "Не удалось экспортировать отчёт: " + ex.Message);
        }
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
        sb.AppendLine($"Причина скрытия/показа: {overlay.LastHideReason}");

        // Расширенные стили окна (0.2.2 П3/П6): аудит WS_EX_*.
        if (overlay.HasWindowHandle)
        {
            long ex = Native.GetExStyle(overlay.Handle);
            string flags = "";
            if ((ex & Native.WS_EX_TRANSPARENT) != 0) flags += " TRANSPARENT";
            if ((ex & Native.WS_EX_LAYERED) != 0) flags += " LAYERED";
            if ((ex & Native.WS_EX_NOACTIVATE) != 0) flags += " NOACTIVATE";
            if ((ex & Native.WS_EX_TOOLWINDOW) != 0) flags += " TOOLWINDOW";
            if ((ex & Native.WS_EX_TOPMOST) != 0) flags += " TOPMOST";
            sb.AppendLine("Стили окна (WS_EX):" +
                          (flags == "" ? " нет флагов" : flags));
            sb.AppendLine("WM_NCHITTEST: кастомный HitTest " +
                          "(интерактив → HTCLIENT, пустое → HTTRANSPARENT); " +
                          "WM_MOUSEACTIVATE → MA_NOACTIVATE");
        }

        // Тест кликабельности и счётчики (0.2.2 П3).
        sb.AppendLine("Тест кликабельности: " +
                      (NexusDesktop.Views.TaskbarOverlayWindow.ClickTestMode
                          ? "ВКЛ" : "выкл"));
        var counts = NexusDesktop.Views.TaskbarOverlayWindow.ClickCounts;
        sb.Append("Счётчики кликов: " +
                  (counts.Count == 0
                      ? "0 (ещё не считались)"
                      : string.Join(", ",
                          counts.Select(kv => $"{kv.Key}={kv.Value}"))));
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

    /// <summary>Полный отчёт диагностики (копирование и экспорт TXT).</summary>
    private string BuildReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== NEXUS Desktop — отчёт диагностики ===");
        sb.AppendLine($"Версия: {App.VersionText}, " +
                      $"{DateTime.Now:dd.MM.yyyy HH:mm:ss}");
        sb.AppendLine();
        sb.AppendLine("--- ЗАПУСК ---");
        sb.AppendLine(StartupSection);
        sb.AppendLine();
        sb.AppendLine("--- СИСТЕМА / МОНИТОРИНГ ---");
        sb.AppendLine(SystemMonitorSection);
        sb.AppendLine();
        sb.AppendLine("--- МУЗЫКА ---");
        sb.AppendLine(MusicSection);
        sb.AppendLine();
        sb.AppendLine("--- ТАСКБАР / МИНИ-ПЛЕЕР ---");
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
        sb.AppendLine();
        sb.AppendLine("Отчёт содержит только служебные данные приложения " +
                      "(без заметок, медиаконтента и файлов пользователя).");
        return sb.ToString();
    }

    private void CopyReportToClipboard()
    {
        try
        {
            Clipboard.SetText(BuildReport());
            App.Toast?.Show("Диагностика",
                "Отчёт скопирован в буфер обмена.");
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
