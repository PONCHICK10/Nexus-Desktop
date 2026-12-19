using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusDesktop.Models;
using NexusDesktop.Services;
using NexusDesktop.ViewModels;
using NexusDesktop.Views;
using NexusDesktop.Widgets;

namespace NexusDesktop;

public partial class App : Application
{
    public const string VersionText = "0.2.2";
    public const string FileVersion = "0.2.2.0";

    public static SettingsService Settings { get; private set; } = null!;
    public static MediaService Media { get; private set; } = null!;
    public static AudioService Audio { get; private set; } = null!;
    public static HotkeyService Hotkeys { get; private set; } = null!;
    public static TrayService Tray { get; private set; } = null!;
    public static ThemeService Theme { get; private set; } = null!;
    public static WidgetManager Widgets { get; private set; } = null!;
    public static SystemMonitorService SystemMonitor { get; private set; } = null!;
    public static NetworkMonitorService? NetworkMonitor { get; set; }
    public static ToastService Toast { get; private set; } = null!;
    public static MainViewModel MainVm { get; private set; } = null!;
    public static TaskbarOverlayWindow? Overlay { get; set; }
    public static DesktopWidgetHostService? WidgetHost { get; private set; }
    public static bool GameModeActive { get; private set; }
    public static bool IsExiting { get; private set; }

    /// <summary>Аргументы текущего запуска.</summary>
    public static StartupArgs Args { get; private set; } = new();

    public sealed class StartupArgs
    {
        public bool Tray { get; set; }
        public bool SafeMode { get; set; }
        public bool DisableWidgets { get; set; }
        public bool Diagnostics { get; set; }
        public bool ResetLayout { get; set; }
        public bool Recovery { get; set; }

        public bool SkipsWidgets => SafeMode || DisableWidgets;
    }

    /// <summary>Режим восстановления: главное окно скрыто до решения.</summary>
    public static bool RecoveryPending { get; private set; }

    private Mutex? _mutex;
    private bool _ownsMutex;
    private bool _exiting;
    private MainWindow? _mainWindowInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        Args = ParseArgs(e.Args);

        // Диагностика — отдельный лёгкий процесс без виджетов и трейя:
        // работает даже когда основной экземпляр завис.
        if (Args.Diagnostics)
        {
            RunDiagnosticsMode(e);
            return;
        }

        // Основной экземпляр держит основной мьютекс; режимы
        // восстановления/безопасного режима — свой, поэтому могут
        // запускаться параллельно с зависшим приложением.
        string mutexName = Args.SkipsWidgets || Args.Recovery
            ? @"Local\NexusDesktopRecovery"
            : @"Local\NexusDesktopApp";

        _mutex = new Mutex(true, mutexName, out bool created);
        if (!created)
        {
            // Второй обычный экземпляр: тихо выходим.
            Shutdown();
            return;
        }

        _ownsMutex = true;
        base.OnStartup(e);

        InstallExceptionLogging();

        bool failedRun = StartupTracker.BeginLaunch(out var previousRun);
        DiagnosticLog.Info("App",
            $"Запуск {VersionText} ({Environment.OSVersion.VersionString}); " +
            $"аргументы: {(e.Args.Length == 0 ? "нет" : string.Join(' ', e.Args))}");

        try
        {
            InitializeCore();
        }
        catch (Exception ex)
        {
            StartupTracker.StageFailed("services", ex.Message);
            MessageBox.Show(
                "NEXUS Desktop не удалось запустить.\n\n" +
                $"{ex.Message}\n\n" +
                $"Журнал: {DiagnosticLog.FilePath}",
                "Ошибка запуска",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        // --reset-layout: только состав и расположение виджетов,
        // всегда с подтверждением и резервной копией настроек.
        if (Args.ResetLayout) HandleResetLayoutArgument();

        // Порядок П2: сначала окно, трей и хоткеи — рабочие БЕЗ
        // виджетов; виджеты грузятся асинхронно после этого.
        StartupTracker.Stage("window");
        MainVm = new MainViewModel();
        var window = new MainWindow();
        window.BindViewModel(MainVm);
        _mainWindowInstance = window;
        MainWindow = window;

        bool trayMode = Args.Tray;
        bool needRecovery =
            (failedRun && !Args.SkipsWidgets) || Args.Recovery;

        // Главное окно показываем сразу — но не в режиме
        // восстановления (там сначала окно восстановления).
        if (!trayMode && !needRecovery) window.Show();

        StartupTracker.Stage("tray");
        WireTray();

        StartupTracker.Stage("hotkeys");
        RegisterHotkeys();

        if (failedRun && !Args.SkipsWidgets && !Args.Recovery)
        {
            // Прошлый запуск упал/завис: показываем окно восстановления,
            // НЕ грузя виджеты (иначе повторим краш).
            ShowRecoveryWindow(previousRun, standalone: false);
            return;
        }

        if (Args.Recovery)
        {
            // Запуск из пункта трея «Восстановление приложения».
            ShowRecoveryWindow(previousRun, standalone: true);
            return;
        }

        ContinueStartup(Args.SkipsWidgets, trayMode);
    }

    /// <summary>
    /// Продолжение нормального запуска после окна восстановления
    /// (или сразу, если восстановление не требуется).
    /// </summary>
    internal static void ContinueStartup(bool skipWidgets, bool trayMode)
    {
        if (Current is not App app) return;
        app.Dispatcher.BeginInvoke(() =>
            app.ContinueStartupCore(skipWidgets, trayMode));
    }

    private async void ContinueStartupCore(bool skipWidgets, bool trayMode)
    {
        if (RecoveryPending)
        {
            RecoveryPending = false;
            if (MainWindow is RecoveryWindow recovery)
                recovery.Close();
            MainWindow = _mainWindowInstance;
            if (!Args.Tray) _mainWindowInstance?.Show();
        }

        try
        {
            if (skipWidgets)
            {
                DiagnosticLog.Info("App",
                    "Виджеты не загружены (безопасный режим / " +
                    "--disable-widgets). Настройки сохранены.");
            }
            else
            {
                StartupTracker.Stage("widgets");
                Widgets.LoadFromSettings();
            }
        }
        catch (Exception ex)
        {
            StartupTracker.StageFailed("widgets", ex.Message);
            DiagnosticLog.Error("App",
                "Сбой загрузки виджетов — приложение продолжает работу", ex);
        }

        try
        {
            // Возврат виджетов на рабочий стол после Win+D /
            // «показать стол».
            WidgetHost = new DesktopWidgetHostService(Widgets);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error("App",
                "DesktopWidgetHostService", ex);
        }

        try
        {
            Widgets.SetEditMode(Settings.Current.EditMode);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Warn("App",
                "SetEditMode: " + ex.Message);
        }

        try
        {
            StartupTracker.Stage("media");
            await Media.InitializeAsync();
        }
        catch (Exception ex)
        {
            StartupTracker.StageFailed("media", ex.Message);
            DiagnosticLog.Error("App", "Медиа-подсистема", ex);
        }

        try
        {
            StartupTracker.Stage("audio");
            Audio.Initialize(Settings.Current.Audio);
        }
        catch (Exception ex)
        {
            StartupTracker.StageFailed("audio", ex.Message);
            DiagnosticLog.Error("App", "Аудио-подсистема", ex);
        }

        ApplyGameMode();

        try
        {
            StartupTracker.Stage("overlay");
            if (Settings.Current.MiniPlayer.Enabled && Overlay is null)
            {
                Overlay = new TaskbarOverlayWindow();
                Overlay.Show();
            }
            else
            {
                RefreshOverlay();
            }
        }
        catch (Exception ex)
        {
            StartupTracker.StageFailed("overlay", ex.Message);
            DiagnosticLog.Error("App", "Мини-плеер", ex);
        }

        // Отражаем состояние автозагрузки из реестра.
        try
        {
            Settings.Current.AutoStart = AutostartService.IsEnabled();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Warn("App",
                "AutostartService: " + ex.Message);
        }

        StartupTracker.Stage("ready");
        StartupTracker.Completed();

        if (trayMode)
        {
            // В трее без главного окна: приложение живёт, пока его
            // не закроют через контекстное меню.
            ShutdownMode = ShutdownMode.OnMainWindowClose;
        }
    }

    /// <summary>
    /// Сервисы создаются без запуска тяжёлых сборщиков: мониторинг
    /// стартует только при появлении подписчиков (виджет «Система»).
    /// </summary>
    private void InitializeCore()
    {
        StartupTracker.Stage("log");
        DiagnosticLog.Info("App", "Журнал диагностики готов");

        StartupTracker.Stage("settings");
        Settings = new SettingsService();
        Settings.Load();

        StartupTracker.Stage("theme");
        Theme = new ThemeService();
        ApplyTheme();

        StartupTracker.Stage("services");
        var cacheRoot = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "NexusDesktop");

        Media = new MediaService(cacheRoot);
        Media.Configure(Settings.Current.MediaSourceMode,
            Settings.Current.MediaSourceId);

        Audio = new AudioService();
        Hotkeys = new HotkeyService();
        Tray = new TrayService();
        Toast = new ToastService();

        // Тяжёлых датчиков на старте нет: таймер сервиса поднимается
        // только при первом подписчике (виджет «Система»).
        SystemMonitor = new SystemMonitorService(
            Settings.Current.SystemMonitor);
        NetworkMonitor = new NetworkMonitorService();

        Widgets = new WidgetManager(Settings);
        Widgets.SettingsRequested += ShowWidgetSettings;

        // Настройки могли измениться в другой копии (окно
        // восстановления): перечитываем перед созданием окна.
        Settings.Load();
    }

    private void InstallExceptionLogging()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            DiagnosticLog.Error("UI",
                "Необработанное исключение UI (обработано)",
                args.Exception);
            args.Handled = true;
            try
            {
                MessageBox.Show(
                    "Произошла непредвиденная ошибка:\n" +
                    args.Exception.Message +
                    "\n\nПодробности: " + DiagnosticLog.FilePath,
                    "NEXUS Desktop",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch { }
        };

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            DiagnosticLog.Error("FATAL",
                "Необработанное исключение — процесс завершается",
                e.ExceptionObject as Exception);
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            DiagnosticLog.Error("Task",
                "Наблюдаемая ошибка задачи", e.Exception);
            e.SetObserved();
        };
    }

    // ------------------------------------------------------------------
    // Аргументы запуска
    // ------------------------------------------------------------------

    private static StartupArgs ParseArgs(string[] args)
    {
        var result = new StartupArgs();
        foreach (var raw in args)
        {
            var arg = raw.Trim().ToLowerInvariant();
            switch (arg)
            {
                case "--tray":
                    result.Tray = true;
                    break;
                case "--safe-mode":
                    result.SafeMode = true;
                    break;
                case "--disable-widgets":
                    result.DisableWidgets = true;
                    break;
                case "--diagnostics":
                    result.Diagnostics = true;
                    break;
                case "--reset-layout":
                    result.ResetLayout = true;
                    break;
                case "--recovery":
                    result.Recovery = true;
                    break;
            }
        }

        return result;
    }

    private void HandleResetLayoutArgument()
    {
        var answer = MessageBox.Show(
            "Сбросить раскладку виджетов?\n\n" +
            "Будут затронуты ТОЛЬКО состав и расположение виджетов. " +
            "Настройки, заметки и оформление не изменятся.\n\n" +
            "Перед сбросом будет создана резервная копия настроек.",
            "Сброс раскладки",
            MessageBoxButton.YesNo, MessageBoxImage.Question);

        if (answer != MessageBoxResult.Yes)
        {
            DiagnosticLog.Info("App",
                "Сброс раскладки отменён пользователем");
            return;
        }

        try
        {
            string backup = Settings.FileName +
                $".layoutbak-{DateTime.Now:yyyyMMdd-HHmmss}";
            if (File.Exists(Settings.FileName))
                File.Copy(Settings.FileName, backup, overwrite: true);

            var current = Settings.Current;
            current.Widgets.Clear();

            // Раскладка по умолчанию: Часы и Музыка.
            current.Widgets.Add(new WidgetInstance
            {
                Type = WidgetTypes.Clock,
                Name = "Часы",
                X = 40, Y = 40, Width = 250, Height = 130
            });
            current.Widgets.Add(new WidgetInstance
            {
                Type = WidgetTypes.Music,
                Name = "Музыка",
                X = 40, Y = 190, Width = 320, Height = 120
            });

            Settings.SaveNow();
            DiagnosticLog.Info("App",
                $"Раскладка сброшена; копия настроек: {backup}");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error("App", "Сброс раскладки", ex);
            MessageBox.Show(
                "Не удалось выполнить сброс раскладки: " + ex.Message,
                "Сброс раскладки",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ------------------------------------------------------------------
    // Режим диагностики (отдельное окно, без виджетов)
    // ------------------------------------------------------------------

    private void RunDiagnosticsMode(StartupEventArgs e)
    {
        _mutex = new Mutex(true, @"Local\NexusDesktopDiag",
            out bool created);
        if (!created)
        {
            Shutdown();
            return;
        }

        _ownsMutex = true;
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        InstallExceptionLogging();

        DiagnosticLog.Info("App",
            $"Диагностический режим {VersionText}");

        try
        {
            Settings = new SettingsService();
            Settings.Load();
            Theme = new ThemeService();
            ApplyTheme();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error("App", "Диагностика: инициализация", ex);
        }

        var window = new DiagnosticsWindow();
        MainWindow = window;
        window.Show();
    }

    /// <summary>Запустить отдельный процесс диагностики.</summary>
    public static void OpenDiagnosticsProcess()
    {
        try
        {
            var exe = Environment.ProcessPath
                ?? Path.Combine(AppContext.BaseDirectory, "Nexus.exe");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = exe,
                Arguments = "--diagnostics",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error("App",
                "Не удалось открыть диагностику", ex);
            MessageBox.Show(
                "Не удалось запустить диагностику: " + ex.Message,
                "Диагностика", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static DiagnosticsWindow? _diagnosticsWindow;

    /// <summary>
    /// Диагностика в основном процессе (полные данные: медиа, плеер,
    /// хоткеи). Окно можно открыть повторно — активируется существующее.
    /// </summary>
    public static void OpenDiagnosticsWindow()
    {
        Current.Dispatcher.BeginInvoke(() =>
        {
            if (_diagnosticsWindow is { IsLoaded: true })
            {
                _diagnosticsWindow.Activate();
                return;
            }

            _diagnosticsWindow = new DiagnosticsWindow();
            _diagnosticsWindow.Show();
        });
    }

    /// <summary>
    /// Запустить отдельный экземпляр с аргументами. Если основной
    /// мьютекс занят (возможно, зависшее приложение) — пользователю
    /// предлагается закрыть его в диспетчере задач.
    /// </summary>
    public static bool SpawnInstance(string args, Window? owner = null)
    {
        try
        {
            if (Mutex.TryOpenExisting(@"Local\NexusDesktopApp", out _))
            {
                MessageBox.Show(owner,
                    "Основной экземпляр NEXUS уже запущен (возможно, " +
                    "завис). Завершите его в диспетчере задач и " +
                    "запустите снова.",
                    "NEXUS Desktop",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            var exe = Environment.ProcessPath
                ?? Path.Combine(AppContext.BaseDirectory, "Nexus.exe");
            System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = args,
                    UseShellExecute = true
                });
            return true;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error("App",
                "Не удалось запустить экземпляр", ex);
            MessageBox.Show(owner,
                "Не удалось запустить приложение: " + ex.Message,
                "NEXUS Desktop",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    /// <summary>Запустить окно восстановления отдельным процессом.</summary>
    public static void OpenRecoveryProcess()
    {
        try
        {
            var exe = Environment.ProcessPath
                ?? Path.Combine(AppContext.BaseDirectory, "Nexus.exe");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = exe,
                Arguments = "--recovery",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error("App",
                "Не удалось открыть восстановление", ex);
            MessageBox.Show(
                "Не удалось запустить восстановление: " + ex.Message,
                "Восстановление", MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void ShowRecoveryWindow(StartupReport? report, bool standalone)
    {
        RecoveryPending = true;
        var recovery = new RecoveryWindow(report, standalone);
        MainWindow = recovery;
        recovery.Show();
        DiagnosticLog.Warn("App",
            $"Открыто окно восстановления (standalone={standalone})");
    }

    // ------------------------------------------------------------------
    // Восстановление: действия окна
    // ------------------------------------------------------------------

    /// <summary>Кнопка «Отключить последний виджет».</summary>
    public static bool RecoveryDisableLastWidget()
    {
        var report = StartupTracker.LoadReport();
        var id = report.WidgetId;
        if (string.IsNullOrEmpty(id))
        {
            MessageBox.Show(
                "Неизвестно, какой виджет вызвал сбой: " +
                "в журнале нет идентификатора.",
                "Восстановление", MessageBoxButton.OK,
                MessageBoxImage.Information);
            return false;
        }

        var instance = Settings.Current.Widgets
            .FirstOrDefault(w => w.Id == id);
        if (instance is null)
        {
            MessageBox.Show(
                "Виджет из прошлого запуска не найден в настройках.",
                "Восстановление", MessageBoxButton.OK,
                MessageBoxImage.Information);
            return false;
        }

        instance.Disabled = true;
        Settings.SaveNow();
        DiagnosticLog.Warn("App",
            $"Виджет '{instance.Name}' ({instance.Type}) отключён " +
            "по запросу восстановления");
        MessageBox.Show(
            $"Виджет «{instance.Name}» отключён. Он останется в " +
            "настройках и может быть включён в диагностике.",
            "Восстановление", MessageBoxButton.OK,
            MessageBoxImage.Information);
        return true;
    }

    /// <summary>Кнопка «Восстановить предыдущие настройки».</summary>
    public static bool RecoveryRestoreSettings()
    {
        var backup = Settings.FileName + ".bak";
        if (!File.Exists(backup))
        {
            MessageBox.Show(
                "Резервная копия настроек не найдена:\n" + backup,
                "Восстановление", MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return false;
        }

        var answer = MessageBox.Show(
            "Восстановить настройки из резервной копии?\n\n" +
            backup +
            "\n\nТекущие настройки будут сохранены в резервную копию.",
            "Восстановление настроек",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return false;

        try
        {
            var currentCopy = Settings.FileName +
                $".replaced-{DateTime.Now:yyyyMMdd-HHmmss}";
            if (File.Exists(Settings.FileName))
                File.Copy(Settings.FileName, currentCopy, overwrite: true);

            File.Copy(backup, Settings.FileName, overwrite: true);
            Settings.Load();
            DiagnosticLog.Info("App",
                $"Настройки восстановлены из {backup}");
            return true;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error("App",
                "Восстановление настроек", ex);
            MessageBox.Show(
                "Не удалось восстановить настройки: " + ex.Message,
                "Восстановление", MessageBoxButton.OK,
                MessageBoxImage.Error);
            return false;
        }
    }

    // ------------------------------------------------------------------
    // Navigation helpers used by view-models
    // ------------------------------------------------------------------

    public static void Navigate(string pageId) => MainVm?.Select(pageId);

    public static void OpenMain()
    {
        if (Current.MainWindow is not MainWindow window) return;
        window.ShowMain();
    }

    public static void ApplyTheme()
    {
        Theme?.Apply(Current, Settings.Current.Theme);

        // Смена темы обновляет все окна: главное — через
        // DynamicResource, виджеты и мини-плеер пересоздаются,
        // потому что часть представлений захватывает кисти при
        // создании.
        try
        {
            Widgets?.RebuildAll();
            RefreshOverlay();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Warn("App",
                "Обновление виджетов после смены темы: " + ex.Message);
        }
    }

    public static void RefreshOverlay()
    {
        Overlay?.RefreshSettings();
    }

    /// <summary>Перезапуск медиа-сервиса (кнопка диагностики).</summary>
    public static void RestartMediaService()
    {
        if (Media is null) return;
        DiagnosticLog.Info("Media", "Ручной перезапуск медиа-сервиса");
        Media.RestartInitialization();
        Toast?.Show("Медиасервис",
            "Перезапущен: повторное подключение к системным сессиям.");
    }

    /// <summary>Перезапуск окна мини-плеера (кнопка диагностики).</summary>
    public static void RestartMiniPlayer()
    {
        DiagnosticLog.Info("MiniPlayer",
            "Ручной перезапуск окна мини-плеера");
        try
        {
            Overlay?.Close();
        }
        catch
        {
            // Окно уже закрыто.
        }

        Overlay = new TaskbarOverlayWindow();
        Overlay.Show();
        Toast?.Show("Мини-плеер", "Окно мини-плеера пересоздано.");
    }

    public static void RegisterHotkeys()
    {
        if (Hotkeys is null || Settings is null) return;

        Hotkeys.HotkeyPressed -= OnHotkey;
        Hotkeys.HotkeyPressed += OnHotkey;

        try
        {
            Hotkeys.RegisterAll(Settings.Current.Hotkeys);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error("Hotkeys", "RegisterAll", ex);
        }
    }

    private static void OnHotkey(string action)
    {
        switch (action)
        {
            case "edit":
                Widgets?.ToggleEditMode();
                break;

            case "audio":
                if (Audio?.SwitchAB() == true &&
                    Settings.Current.Audio.SwitchToast)
                {
                    var device = Audio.DefaultDevice;
                    Toast?.Show("Аудиоустройство",
                        device?.Name ?? "Переключено");
                }
                break;

            case "widgets":
                Widgets?.ToggleVisible();
                break;

            case "miniplayer":
                Settings.Current.MiniPlayer.Enabled =
                    !Settings.Current.MiniPlayer.Enabled;
                Settings.Save();

                if (Settings.Current.MiniPlayer.Enabled)
                {
                    if (Overlay is null)
                    {
                        Overlay = new TaskbarOverlayWindow();
                        Overlay.Show();
                    }
                    else
                    {
                        Overlay.RefreshSettings();
                    }
                }
                else
                {
                    Overlay?.Close();
                    Overlay = null;
                }

                break;

            case "open":
                OpenMain();
                break;
        }
    }

    // ------------------------------------------------------------------
    // Tray
    // ------------------------------------------------------------------

    private void WireTray()
    {
        Tray.OpenMainRequested = OpenMain;
        Tray.ToggleEditModeRequested = () => Widgets.ToggleEditMode();
        Tray.AddWidgetRequested = () => { OpenMain(); Navigate("widgets"); };
        Tray.ToggleWidgetsRequested = () => Widgets.ToggleVisible();
        Tray.ToggleMiniPlayerRequested = () => OnHotkey("miniplayer");
        Tray.EndInteractionRequested = () =>
        {
            var wasActive = WidgetInteraction.State !=
                WidgetInteractionState.Idle;
            WidgetInteraction.ForceEnd();
            Toast?.Show("Перемещение",
                wasActive
                    ? "Операция завершена, мышь разблокирована."
                    : "Активных операций нет.");
        };
        Tray.SwitchAudioRequested = () => OnHotkey("audio");
        Tray.OpenSettingsRequested = () => { OpenMain(); Navigate("settings"); };
        Tray.OpenAudioPageRequested = () => { OpenMain(); Navigate("audio"); };
        Tray.RecoveryRequested = OpenRecoveryProcess;
        Tray.DiagnosticsRequested = OpenDiagnosticsWindow;
        Tray.ExitRequested = ExitApplication;
        Tray.ApplyProfileRequested = name =>
        {
            if (MainVm?.Page("profiles") is ProfilesViewModel vm)
                vm.ApplyProfile(name);
            else
                new ProfilesViewModel().ApplyProfile(name);

            Tray.RebuildProfileItems(Settings.Current.Profiles,
                Settings.Current.ActiveProfile);
        };

        Tray.AudioMenuSource = menu =>
        {
            if (Audio is null) return;

            foreach (var device in Audio.Devices)
            {
                var item = new System.Windows.Forms.ToolStripMenuItem(
                    device.Name)
                {
                    Checked = device.IsDefault
                };

                var id = device.Id;
                item.Click += (_, _) =>
                {
                    Audio.SwitchToDevice(id);
                    if (Settings.Current.Audio.SwitchToast)
                        Toast?.Show("Аудиоустройство", device.Name);
                };

                menu.Items.Add(item);
            }
        };

        try
        {
            Tray.Initialize(Settings.Current.Audio,
                Settings.Current.Profiles,
                Settings.Current.ActiveProfile);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error("App", "Трей", ex);
        }
    }

    // ------------------------------------------------------------------
    // Widget settings dialog
    // ------------------------------------------------------------------

    private void ShowWidgetSettings(WidgetInstance instance)
    {
        var dialog = new WidgetSettingsWindow(instance);
        dialog.Owner = MainWindow;
        dialog.ShowDialog();
    }

    // ------------------------------------------------------------------
    // Game mode
    // ------------------------------------------------------------------

    public static void ApplyGameMode()
    {
        GameModeActive = Settings.Current.GameMode;

        // Game mode hides extra overlays and lowers update rates.
        Overlay?.SetGameMode(GameModeActive);

        if (GameModeActive)
        {
            SystemMonitor.Stop();
        }
        else
        {
            SystemMonitor.Start();
        }

        App.Overlay?.RefreshSettings();
    }

    // ------------------------------------------------------------------
    // Theme / UI restart helpers
    // ------------------------------------------------------------------

    public static void RestartUi()
    {
        Settings.Load();
        // ApplyTheme уже пересоздаёт виджеты и обновляет мини-плеер.
        ApplyTheme();
        MainVm = new MainViewModel();
        if (Current.MainWindow is MainWindow window)
            window.BindViewModel(MainVm);
        Tray?.RebuildProfileItems(Settings.Current.Profiles,
            Settings.Current.ActiveProfile);
    }

    public static void ResetAllSettings()
    {
        var answer = MessageBox.Show(
            "Сбросить ВСЕ настройки к значениям по умолчанию?\n\n" +
            "Будут затронуты: расположение и состав виджетов, " +
            "оформление, хоткеи и параметры интерфейса.\n\n" +
            "Продолжить?",
            "Полный сброс",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (answer != MessageBoxResult.Yes) return;

        Settings.Reset();
        ApplyTheme();
        Tray?.RebuildProfileItems(Settings.Current.Profiles,
            Settings.Current.ActiveProfile);
        Toast?.Show("Настройки",
            "Настройки сброшены до значений по умолчанию.");
    }

    // ------------------------------------------------------------------
    // Shutdown
    // ------------------------------------------------------------------

    public void ExitApplication()
    {
        if (_exiting || IsExiting) return;
        _exiting = true;
        IsExiting = true;

        try
        {
            Settings?.SaveNow();
        }
        catch { }

        Widgets?.Dispose();
        WidgetHost?.Dispose();
        Overlay?.Close();
        Tray?.Dispose();
        Hotkeys?.Dispose();
        Media?.Dispose();
        Audio?.Dispose();
        SystemMonitor?.Dispose();
        NetworkMonitor?.Dispose();

        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            Settings?.SaveNow();
        }
        catch { }

        if (_ownsMutex)
        {
            try { _mutex?.ReleaseMutex(); }
            catch { }
        }

        _mutex?.Dispose();
        base.OnExit(e);
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        ExitApplication();
    }

    // ------------------------------------------------------------------
    // Wallpaper thumbnails (pre-generated to avoid re-decoding).
    // ------------------------------------------------------------------

    private const int ThumbnailWidth = 480;
    private const int ThumbnailHeight = 270;

    public static string ThumbnailsFolder =>
        Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),
            "NexusDesktop", "WallpaperThumbnails");

    private static readonly object ThumbLock = new();

    public static string GetWallpaperThumbnail(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return path;

        var safeName = string.Join("_",
            path.Split(Path.GetInvalidFileNameChars()));
        var cacheName = $"{safeName}_{ThumbnailWidth}x{ThumbnailHeight}.jpg";
        var cachePath = Path.Combine(ThumbnailsFolder, cacheName);

        try
        {
            Directory.CreateDirectory(ThumbnailsFolder);

            if (File.Exists(cachePath))
            {
                var sourceTime = File.GetLastWriteTime(path);
                if (sourceTime <= File.GetLastWriteTime(cachePath))
                    return cachePath;
            }

            lock (ThumbLock)
            {
                if (File.Exists(cachePath)) return cachePath;

                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(path, UriKind.Absolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = ThumbnailWidth;
                bitmap.EndInit();
                bitmap.Freeze();

                double scale = Math.Min(
                    (double)ThumbnailWidth / bitmap.PixelWidth,
                    (double)ThumbnailHeight / bitmap.PixelHeight);

                var transformed = new TransformedBitmap(bitmap,
                    new ScaleTransform(scale, scale));
                transformed.Freeze();

                var encoder = new JpegBitmapEncoder
                {
                    QualityLevel = 85
                };
                encoder.Frames.Add(BitmapFrame.Create(transformed));

                using (var stream = File.Create(cachePath))
                    encoder.Save(stream);

                return cachePath;
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Warn("App",
                $"Не удалось создать миниатюру: {ex.Message}");
            return path;
        }
    }
}
