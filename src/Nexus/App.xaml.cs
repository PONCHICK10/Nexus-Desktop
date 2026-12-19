using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using NexusDesktop.Models;
using NexusDesktop.Services;
using NexusDesktop.ViewModels;
using NexusDesktop.Views;
using NexusDesktop.Widgets;

namespace NexusDesktop;

public partial class App : Application
{
    public const string VersionText = "0.2.1 Stability";

    public static SettingsService Settings { get; private set; } = null!;
    public static MediaService Media { get; private set; } = null!;
    public static AudioService Audio { get; private set; } = null!;
    public static HotkeyService Hotkeys { get; private set; } = null!;
    public static TrayService Tray { get; private set; } = null!;
    public static ThemeService Theme { get; private set; } = null!;
    public static WidgetManager Widgets { get; private set; } = null!;
    public static SystemMonitorService SystemMonitor { get; private set; } = null!;
    public static NetworkMonitorService? NetworkMonitor { get; private set; }
    public static ToastService Toast { get; private set; } = null!;
    public static MainViewModel MainVm { get; private set; } = null!;
    public static TaskbarOverlayWindow? Overlay { get; private set; }
    public static DesktopWidgetHostService? WidgetHost { get; private set; }
    public static bool GameModeActive { get; private set; }
    public static bool IsExiting { get; private set; }

    private Mutex? _mutex;
    private bool _ownsMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(true, @"Local\NexusDesktopApp", out bool first);
        if (!first)
        {
            // Another instance is running: ask it to open and quit.
            Shutdown();
            return;
        }

        _ownsMutex = true;
        bool startHidden = e.Args.Any(a =>
            string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));

        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            try
            {
                MessageBox.Show(
                    "Произошла непредвиденная ошибка:\n" +
                    args.Exception.Message,
                    "NEXUS Desktop",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            catch { }
        };

        Settings = new SettingsService();
        Settings.Load();

        Theme = new ThemeService();
        ApplyTheme();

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
        SystemMonitor = new SystemMonitorService();
        SystemMonitor.Start();

        Widgets = new WidgetManager(Settings);

        _ = InitializeAsync(startHidden);
    }

    private async Task InitializeAsync(bool startHidden)
    {
        try
        {
            await Media.InitializeAsync();
        }
        catch { }

        try
        {
            Audio.Initialize(Settings.Current.Audio);
        }
        catch { }

        RegisterHotkeys();

        Widgets.SettingsRequested += ShowWidgetSettings;
        Widgets.LoadFromSettings();

        // Возврат виджетов на рабочий стол после Win+D / «показать стол».
        WidgetHost = new DesktopWidgetHostService(Widgets);

        try
        {
            Widgets.SetEditMode(Settings.Current.EditMode);
        }
        catch { }

        ApplyGameMode();
        WireTray();

        // Taskbar mini-player overlay
        if (Settings.Current.MiniPlayer.Enabled)
        {
            Overlay = new TaskbarOverlayWindow();
            Overlay.Show();
        }

        MainVm = new MainViewModel();

        var window = new MainWindow();
        MainWindow = window;

        if (!startHidden)
            window.Show();

        // Reflect autostart state stored in settings against the registry.
        Settings.Current.AutoStart = AutostartService.IsEnabled();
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

    public static void ApplyTheme() =>
        Theme?.Apply(Current, Settings.Current.Theme);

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
        catch { }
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
        ApplyTheme();
        Widgets?.RebuildAll();
        RefreshOverlay();
        MainVm = new MainViewModel();
        if (Current.MainWindow is MainWindow window)
            window.BindViewModel(MainVm);
        Tray?.RebuildProfileItems(Settings.Current.Profiles,
            Settings.Current.ActiveProfile);
    }

    public static void ResetAllSettings()
    {
        Settings.Reset();
        ApplyTheme();
        Widgets?.RebuildAll();
        RefreshOverlay();
        Tray?.RebuildProfileItems(Settings.Current.Profiles,
            Settings.Current.ActiveProfile);
        Toast?.Show("Настройки", "Настройки сброшены до значений по умолчанию.");
    }

    public void ExitApplication()
    {
        if (IsExiting) return;
        IsExiting = true;

        try
        {
            Settings.SaveNow();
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
}
