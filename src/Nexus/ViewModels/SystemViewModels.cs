using System;
using System.Collections.ObjectModel;
using System.Linq;
using NexusDesktop.Models;
using NexusDesktop.Services;

namespace NexusDesktop.ViewModels;

// ----------------------------------------------------------------------
// Горячие клавиши
// ----------------------------------------------------------------------

public class HotkeyItemViewModel : ViewModelBase
{
    public HotkeyItemViewModel(string id, string action, string binding)
    {
        Id = id;
        Action = action;
        _binding = binding;
    }

    public string Id { get; }
    public string Action { get; }
    private string _binding;
    public string Binding
    {
        get => _binding;
        set
        {
            if (!SetProperty(ref _binding, value)) return;
            App.Settings.Current.Hotkeys.Set(Id, value);
            App.Settings.Save();
            App.RegisterHotkeys();
        }
    }

    private bool _conflict;
    public bool Conflict => _conflict;

    public void MarkConflict()
    {
        _conflict = true;
        OnPropertyChanged(nameof(Conflict));
    }
}

public class HotkeysViewModel : ViewModelBase
{
    public HotkeysViewModel()
    {
        Reset = new RelayCommand(() =>
        {
            App.Settings.Current.Hotkeys.ResetDefaults();
            App.Settings.Save();
            App.RegisterHotkeys();
            Rebuild();
        });
    }

    public string Heading => "Горячие клавиши";
    public string Subheading => "Глобальные сочетания NEXUS";
    public string ConflictNote =>
        "Если сочетание занято другой программой, NEXUS сообщит об этом " +
        "и предложит выбрать другое. Нажмите на клавишу в поле, чтобы " +
        "изменить сочетание.";

    public ObservableCollection<HotkeyItemViewModel> Items { get; } = new();
    public RelayCommand Reset { get; }

    public void Rebuild()
    {
        Items.Clear();

        foreach (var (id, action, binding) in
                 App.Settings.Current.Hotkeys.All())
        {
            Items.Add(new HotkeyItemViewModel(id, action, binding));
        }
    }

    public void Attach()
    {
        Rebuild();
        if (App.Hotkeys is not null)
        {
            App.Hotkeys.HotkeyFailed -= OnFailed;
            App.Hotkeys.HotkeyFailed += OnFailed;
        }
    }

    public void Detach()
    {
        if (App.Hotkeys is not null)
            App.Hotkeys.HotkeyFailed -= OnFailed;
    }

    private void OnFailed(string actionId, string binding)
    {
        var item = Items.FirstOrDefault(i => i.Id == actionId);
        if (item is null) return;

        item.MarkConflict();
        App.Toast?.Show("Горячая клавиша занята",
            $"{item.Action}: {binding} используется другой программой.");
    }
}

// ----------------------------------------------------------------------
// Настройки
// ----------------------------------------------------------------------

public class SettingsViewModel : ViewModelBase
{
    public SettingsViewModel()
    {
        OpenDataFolder = new RelayCommand(() =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics
                    .ProcessStartInfo(App.Settings.Folder)
                    { UseShellExecute = true });
            }
            catch { }
        });

        Reset = new RelayCommand(() =>
        {
            App.ResetAllSettings();
            RaiseAll();
        });
    }

    public string Heading => "Настройки";
    public string Subheading => "Автозапуск, уведомления и резервные копии";

    public string DataFolder => App.Settings.Folder;

    public bool AutoStart
    {
        get => App.Settings.Current.AutoStart;
        set
        {
            App.Settings.Current.AutoStart = value;
            AutostartService.SetEnabled(value);
            App.Settings.Save();
            OnPropertyChanged();
        }
    }

    public bool TrayAudioIcon
    {
        get => App.Settings.Current.TrayAudioIcon;
        set
        {
            App.Settings.Current.TrayAudioIcon = value;
            App.Settings.Current.Audio.ShowTrayIcon = value;
            App.Settings.Save();
            App.Tray?.SyncAudioIcon();
            OnPropertyChanged();
        }
    }

    public bool ToastNotifications
    {
        get => App.Settings.Current.ToastNotifications;
        set
        {
            App.Settings.Current.ToastNotifications = value;
            App.Settings.Save();
            OnPropertyChanged();
        }
    }

    public RelayCommand OpenDataFolder { get; }
    public RelayCommand Reset { get; }

    public string Export(string path)
    {
        try
        {
            App.Settings.Export(path);
            return "Резервная копия сохранена.";
        }
        catch (Exception ex)
        {
            return "Ошибка экспорта: " + ex.Message;
        }
    }

    public string Import(string path)
    {
        var ok = App.Settings.Import(path, out var error);
        if (!ok) return error;

        App.RestartUi();
        return "Настройки импортированы. Интерфейс обновлён.";
    }

    public void Attach() => RaiseAll();
    public void Detach() { }

    private void RaiseAll()
    {
        OnPropertyChanged(nameof(AutoStart));
        OnPropertyChanged(nameof(TrayAudioIcon));
        OnPropertyChanged(nameof(ToastNotifications));
        OnPropertyChanged(nameof(DataFolder));
    }
}

// ----------------------------------------------------------------------
// Обновления
// ----------------------------------------------------------------------

public class UpdatesViewModel : ViewModelBase
{
    private bool _checking;
    private string _status = "Нажмите «Проверить обновления».";
    private string _latestTag = "";

    public UpdatesViewModel()
    {
        Check = new AsyncRelayCommand(CheckAsync);
        OpenReleases = new RelayCommand(() =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics
                    .ProcessStartInfo(
                        "https://github.com/PONCHICK10/Nexus-Desktop/releases")
                    { UseShellExecute = true });
            }
            catch { }
        });
    }

    public string Heading => "Обновления";
    public string Subheading => "Проверка новых версий NEXUS";
    public string CurrentVersion => App.VersionText;
    public string Status => _checking ? "Проверка..." : _status;
    public bool IsChecking => _checking;

    public AsyncRelayCommand Check { get; }
    public RelayCommand OpenReleases { get; }

    private async System.Threading.Tasks.Task CheckAsync()
    {
        if (_checking) return;

        _checking = true;
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(IsChecking));

        try
        {
            using var client = new System.Net.Http.HttpClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("NEXUS-Desktop");
            client.Timeout = TimeSpan.FromSeconds(15);

            var json = await client.GetStringAsync(
                "https://api.github.com/repos/PONCHICK10/Nexus-Desktop" +
                "/releases/latest");

            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            _latestTag = tag;

            var current = App.VersionText.Split(' ')[0];
            var parts = tag.TrimStart('v').Split('-')[0].Split('.');
            var latestVersion = string.Join('.', parts.Take(3));

            _status = IsNewer(latestVersion, current)
                ? $"Доступна новая версия: {tag}"
                : $"Установлена последняя версия ({current}).";
        }
        catch (Exception ex)
        {
            _status = "Не удалось проверить обновления: " + ex.Message;
        }
        finally
        {
            _checking = false;
            OnPropertyChanged(nameof(Status));
            OnPropertyChanged(nameof(IsChecking));
        }
    }

    public static bool IsNewer(string candidate, string current)
    {
        var a = candidate.Split('.');
        var b = current.Split('.');

        for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            int av = i < a.Length && int.TryParse(a[i], out var x) ? x : 0;
            int bv = i < b.Length && int.TryParse(b[i], out var y) ? y : 0;
            if (av != bv) return av > bv;
        }

        return false;
    }

    public void Attach() { }
    public void Detach() { }
}

// ----------------------------------------------------------------------
// О программе
// ----------------------------------------------------------------------

public class AboutViewModel : ViewModelBase
{
    public AboutViewModel()
    {
        OpenRepository = new RelayCommand(() => Open(
            "https://github.com/PONCHICK10/Nexus-Desktop"));
        OpenIssues = new RelayCommand(() => Open(
            "https://github.com/PONCHICK10/Nexus-Desktop/issues"));
    }

    public string Heading => "О программе";
    public string Subheading => "NEXUS Desktop — персонализация рабочего стола";
    public string Version => App.VersionText;
    public string Description =>
        "NEXUS — приложение для персонализации рабочего стола Windows 11: " +
        "виджеты, управление мультимедиа и аудиоустройствами, " +
        "мини-плеер на панели задач и профили оформления.";
    public string Privacy =>
        "Без рекламы, регистрации и телеметрии. Данные хранятся только " +
        "на вашем компьютере. Сетевые запросы выполняются только для " +
        "проверки обновлений и явно выбранных сетевых функций.";

    public RelayCommand OpenRepository { get; }
    public RelayCommand OpenIssues { get; }

    private static void Open(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics
                .ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { }
    }

    public void Attach() { }
    public void Detach() { }
}
