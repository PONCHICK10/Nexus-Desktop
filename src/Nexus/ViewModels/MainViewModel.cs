using System;
using System.Collections.Generic;
using System.Linq;

namespace NexusDesktop.ViewModels;

public sealed record NavItem(
    string Id, string Title, string IconPath, string Subtitle);

public sealed record NavGroup(string Title, IReadOnlyList<NavItem> Items);

public class MainViewModel : ViewModelBase
{
    private readonly Dictionary<string, ViewModelBase> _pages = new();
    private ViewModelBase? _currentPage;
    private string _currentPageId = "";

    public MainViewModel()
    {
        Register("dashboard", new DashboardViewModel());
        Register("desktop", new DesktopViewModel());
        Register("widgets", new WidgetsViewModel());
        Register("taskbar", new TaskbarViewModel());
        Register("music", new MusicViewModel());
        Register("audio", new AudioViewModel());
        Register("appearance", new AppearanceViewModel());
        Register("wallpapers", new WallpapersViewModel());
        Register("profiles", new ProfilesViewModel());
        Register("hotkeys", new HotkeysViewModel());
        Register("settings", new SettingsViewModel());
        Register("diagnostics", new DiagnosticsViewModel());
        Register("updates", new UpdatesViewModel());
        Register("about", new AboutViewModel());

        Select("dashboard");
    }

    private void Register(string id, ViewModelBase page) => _pages[id] = page;

    public IReadOnlyList<NavGroup> Groups { get; } = BuildGroups();

    private static IReadOnlyList<NavGroup> BuildGroups()
    {
        var groups = new List<NavGroup>
        {
            new("ОСНОВНОЕ", new List<NavItem>
            {
                new("dashboard", "Главная",
                    "M3 11 L12 3 L21 11 V21 H15 V15 H9 V21 H3 Z",
                    "Обзор текущего состояния"),
                new("desktop", "Рабочий стол",
                    "M3 4 H21 V16 H3 Z M9 20 H15 M12 16 V20",
                    "Режим редактирования и слои"),
                new("widgets", "Виджеты",
                    "M4 4 H10 V10 H4 Z M14 4 H20 V10 H14 Z M4 14 H10 V20 H4 Z M14 14 H20 V20 H14 Z",
                    "Библиотека и настройки"),
                new("taskbar", "Панель задач",
                    "M3 5 H21 V15 H3 Z M3 17 H21 V21 H3 Z M6 19 H8",
                    "Мини-плеер поверх панели задач")
            })
        };

        groups.AddRange(Navigation.ExtraGroups);
        return groups;
    }

    public string CurrentPageId => _currentPageId;

    public ViewModelBase? CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }

    public event Action<string>? PageChanged;

    public void Select(string id)
    {
        if (!_pages.TryGetValue(id, out var page)) return;

        _currentPageId = id;
        CurrentPage = page;
        OnPropertyChanged(nameof(CurrentPageId));
        PageChanged?.Invoke(id);
    }

    public ViewModelBase Page(string id) => _pages[id];
}

/// <summary>
/// Additional navigation groups are supplied by the window code-behind
/// (icons need Geometry conversion), keeping the VM UI-framework agnostic.
/// </summary>
public static class Navigation
{
    public static readonly NavGroup[] ExtraGroups =
    {
        new("МУЛЬТИМЕДИА", new List<NavItem>
        {
            new("music", "Музыка",
                "M9 17.5 a2.5 2.5 0 1 1 -2.5 -2.5 a2.5 2.5 0 0 1 2.5 2.5 Z M9 17.5 V6 L18 4 V15.5",
                "Системные медиасессии"),
            new("audio", "Аудио",
                "M4 9 H8 L13 5 V19 L8 15 H4 Z M16 9 a4 4 0 0 1 0 6 M18.5 6.5 a8 8 0 0 1 0 11",
                "Наушники и динамики")
        }),
        new("ПЕРСОНАЛИЗАЦИЯ", new List<NavItem>
        {
            new("appearance", "Оформление",
                "M5 19 L9 15 M15 5 a3 3 0 1 1 4 4 L9 19 H5 Z",
                "Темы и цвета"),
            new("wallpapers", "Обои",
                "M3 5 H21 V19 H3 Z M3 16 L9 11 L13 14 L17 11 L21 14 M8.5 9 a1.5 1.5 0 1 0 0 -3 a1.5 1.5 0 0 0 0 3",
                "Совместимость с Wallpaper Engine"),
            new("profiles", "Профили",
                "M8 11 a3.5 3.5 0 1 0 0 -7 a3.5 3.5 0 0 0 0 7 Z M2.5 20 a5.5 5.5 0 0 1 11 0 M16 5.5 a3.5 3.5 0 0 1 0 7 M17 14.5 a5.5 5.5 0 0 1 4.5 5.5",
                "Состояния рабочего стола")
        }),
        new("СИСТЕМА", new List<NavItem>
        {
            new("hotkeys", "Горячие клавиши",
                "M3 7 H21 V17 H3 Z M7 11 H7.01 M11 11 H11.01 M15 11 H15.01 M8 14 H16",
                "Глобальные сочетания"),
            new("settings", "Настройки",
                "M12 9.5 a2.5 2.5 0 1 0 0 5 a2.5 2.5 0 0 0 0 -5 M12 2 V5 M12 19 V22 M2 12 H5 M19 12 H22 M4.9 4.9 L7 7 M17 17 L19.1 19.1 M19.1 4.9 L17 7 M7 17 L4.9 19.1",
                "Автозапуск и резервные копии"),
            new("diagnostics", "Диагностика",
                "M3 12 H7 L9 6 L13 18 L15 12 H21 M12 3 V5 M12 19 V21",
                "Состояние подсистем и журнал"),
            new("updates", "Обновления",
                "M12 3 V14 M7 10 L12 15 L17 10 M4 20 H20",
                "Проверка новых версий"),
            new("about", "О программе",
                "M12 21 a9 9 0 1 0 0 -18 a9 9 0 0 0 0 18 Z M12 11 V16 M12 8 H12.01",
                "Версия и лицензия")
        })
    };
}
