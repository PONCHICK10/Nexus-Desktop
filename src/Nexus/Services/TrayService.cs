using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using NexusDesktop.Models;

namespace NexusDesktop.Services;

/// <summary>
/// System tray icons: the main NEXUS icon plus an optional audio device
/// icon with instant headphones / speakers switching.
/// </summary>
public sealed class TrayService : IDisposable
{
    private NotifyIcon? _main;
    private NotifyIcon? _audio;
    private ToolStripMenuItem? _profilesMenu;
    private bool _disposed;

    public Action? OpenMainRequested;
    public Action? ToggleEditModeRequested;
    public Action? AddWidgetRequested;
    public Action? ToggleWidgetsRequested;
    public Action? ToggleMiniPlayerRequested;
    public Action? SwitchAudioRequested;
    public Action? OpenSettingsRequested;
    public Action? RecoveryRequested;
    public Action? DiagnosticsRequested;
    public Action? ExitRequested;
    public Action<string>? ApplyProfileRequested;
    public Action? OpenAudioPageRequested;
    public Action<string>? SwitchDeviceRequested;
    public Action? EndInteractionRequested;

    public void Initialize(AudioSettings audioSettings,
        IReadOnlyList<ProfileModel> profiles, string activeProfile)
    {
        _main = new NotifyIcon
        {
            Icon = LoadIcon("Nexus"),
            Text = "NEXUS Desktop",
            Visible = true,
            ContextMenuStrip = BuildMainMenu(profiles, activeProfile)
        };

        _main.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                OpenMainRequested?.Invoke();
        };

        if (audioSettings.ShowTrayIcon)
            EnableAudioIcon();
    }

    // ------------------------------------------------------------------
    // Main icon
    // ------------------------------------------------------------------

    private ContextMenuStrip BuildMainMenu(
        IReadOnlyList<ProfileModel> profiles, string activeProfile)
    {
        var menu = new ContextMenuStrip();

        menu.Items.Add("Открыть NEXUS", null,
            (_, _) => OpenMainRequested?.Invoke());

        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add("Редактировать рабочий стол", null,
            (_, _) => ToggleEditModeRequested?.Invoke());

        menu.Items.Add("Добавить виджет", null,
            (_, _) => AddWidgetRequested?.Invoke());

        menu.Items.Add("Показать / скрыть виджеты", null,
            (_, _) => ToggleWidgetsRequested?.Invoke());

        menu.Items.Add("Показать / скрыть мини-плеер", null,
            (_, _) => ToggleMiniPlayerRequested?.Invoke());

        // Аварийная команда: залипшее перетаскивание/изменение размера.
        menu.Items.Add("Завершить перемещение мыши", null,
            (_, _) => EndInteractionRequested?.Invoke());

        menu.Items.Add("Переключить аудиоустройство", null,
            (_, _) => SwitchAudioRequested?.Invoke());

        _profilesMenu = new ToolStripMenuItem("Выбрать профиль");
        RebuildProfileItems(profiles, activeProfile);
        menu.Items.Add(_profilesMenu);

        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add("Настройки", null,
            (_, _) => OpenSettingsRequested?.Invoke());

        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add("Восстановление приложения", null,
            (_, _) => RecoveryRequested?.Invoke());
        menu.Items.Add("Диагностика", null,
            (_, _) => DiagnosticsRequested?.Invoke());

        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add("Выход", null,
            (_, _) => ExitRequested?.Invoke());

        return menu;
    }

    public void RebuildProfileItems(IReadOnlyList<ProfileModel> profiles,
        string activeProfile)
    {
        if (_profilesMenu is null) return;

        _profilesMenu.DropDownItems.Clear();

        foreach (var profile in profiles)
        {
            var item = new ToolStripMenuItem(profile.Name)
            {
                Checked = string.Equals(profile.Name, activeProfile,
                    StringComparison.Ordinal)
            };

            var name = profile.Name;
            item.Click += (_, _) => ApplyProfileRequested?.Invoke(name);
            _profilesMenu.DropDownItems.Add(item);
        }
    }

    // ------------------------------------------------------------------
    // Audio icon
    // ------------------------------------------------------------------

    public void EnableAudioIcon()
    {
        if (_audio is not null || _disposed) return;

        _audio = new NotifyIcon
        {
            Icon = LoadIcon("IconAudioNeutral"),
            Text = "NEXUS: аудиоустройство",
            Visible = true,
            ContextMenuStrip = new ContextMenuStrip()
        };

        _audio.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                SwitchAudioRequested?.Invoke();
        };

        _audio.ContextMenuStrip.Opening += (_, _) => RebuildAudioMenu();
    }

    public void DisableAudioIcon()
    {
        if (_audio is null) return;

        _audio.Visible = false;
        _audio.Dispose();
        _audio = null;
    }

    private void RebuildAudioMenu()
    {
        if (_audio?.ContextMenuStrip is not ContextMenuStrip menu) return;

        menu.Items.Clear();

        AudioMenuSource?.Invoke(menu);

        if (menu.Items.Count > 0)
            menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add("Настройки аудио", null,
            (_, _) => OpenAudioPageRequested?.Invoke());
    }

    /// <summary>App supplies the device list for the audio menu.</summary>
    public Action<ContextMenuStrip>? AudioMenuSource;

    public void UpdateAudioIcon(string iconKey, string tooltip)
    {
        if (_audio is null || _disposed) return;

        try
        {
            _audio.Icon = LoadIcon(iconKey);
            _audio.Text = tooltip.Length <= 63 ? tooltip : tooltip[..63];
        }
        catch { }
    }

    /// <summary>Enables or disables the audio tray icon per settings.</summary>
    public void SyncAudioIcon()
    {
        if (_disposed) return;

        bool enabled = App.Settings?.Current.TrayAudioIcon == true &&
                       App.Settings.Current.Audio.ShowTrayIcon;

        if (enabled) EnableAudioIcon();
        else DisableAudioIcon();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_main is not null)
        {
            _main.Visible = false;
            _main.Dispose();
            _main = null;
        }

        DisableAudioIcon();
    }

    private static Icon LoadIcon(string resource)
    {
        try
        {
            var stream = System.Windows.Application.GetResourceStream(
                new Uri($"pack://application:,,,/Assets/{resource}.ico",
                    UriKind.Absolute));

            if (stream is not null)
            {
                using var s = stream.Stream;
                return new Icon(s);
            }
        }
        catch { }

        try
        {
            var exe = Environment.ProcessPath;
            if (exe is not null && File.Exists(exe))
                return Icon.ExtractAssociatedIcon(exe)!;
        }
        catch { }

        return SystemIcons.Application;
    }
}
