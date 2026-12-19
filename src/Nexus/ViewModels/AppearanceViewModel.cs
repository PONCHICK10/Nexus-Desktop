using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Media;
using NexusDesktop.Models;
using NexusDesktop.Services;

namespace NexusDesktop.ViewModels;

public class AppearanceViewModel : ViewModelBase
{
    private ThemeSettings Theme => App.Settings.Current.Theme;

    public AppearanceViewModel()
    {
        Themes = ThemeService.Themes
            .Select(t => new ThemeOption(t.Id, t.Title, t.Hint))
            .ToList();
    }

    public string Heading => "Оформление";
    public string Subheading => "Темы, цвета и эффекты NEXUS";

    public ObservableCollection<ThemeOption> ThemesList { get; } = new();
    public System.Collections.Generic.IReadOnlyList<ThemeOption> Themes { get; }

    public string SelectedTheme
    {
        get => Theme.Name;
        set
        {
            if (Theme.Name == value) return;
            Theme.Name = value;
            ApplyTheme();
        }
    }

    // Custom colours ---------------------------------------------------
    public string WindowBackground { get => Theme.WindowBackground; set { Theme.WindowBackground = Normalize(value, Theme.WindowBackground); ApplyCustom(); } }
    public string SidebarColor { get => Theme.Sidebar; set { Theme.Sidebar = Normalize(value, Theme.Sidebar); ApplyCustom(); } }
    public string CardColor { get => Theme.Card; set { Theme.Card = Normalize(value, Theme.Card); ApplyCustom(); } }
    public string CardHoverColor { get => Theme.CardHover; set { Theme.CardHover = Normalize(value, Theme.CardHover); ApplyCustom(); } }
    public string Accent { get => Theme.Accent; set { Theme.Accent = Normalize(value, Theme.Accent); ApplyCustom(); } }
    public string Accent2 { get => Theme.Accent2; set { Theme.Accent2 = Normalize(value, Theme.Accent2); ApplyCustom(); } }
    public string TextColor { get => Theme.Text; set { Theme.Text = Normalize(value, Theme.Text); ApplyCustom(); } }
    public string TextSecondaryColor { get => Theme.TextSecondary; set { Theme.TextSecondary = Normalize(value, Theme.TextSecondary); ApplyCustom(); } }

    public double CardOpacity
    {
        get => Theme.CardOpacity;
        set { Theme.CardOpacity = Math.Clamp(value, 0.3, 1); ApplyTheme(); }
    }

    public double CornerRadius
    {
        get => Theme.CornerRadius;
        set { Theme.CornerRadius = Math.Clamp(value, 0, 28); ApplyTheme(); }
    }

    public bool Animations
    {
        get => Theme.Animations;
        set { Theme.Animations = value; ApplyTheme(); }
    }

    public bool Blur
    {
        get => Theme.Blur;
        set { Theme.Blur = value; ApplyTheme(); }
    }

    public bool Shadows
    {
        get => Theme.Shadows;
        set { Theme.Shadows = value; ApplyTheme(); }
    }

    public bool Borders
    {
        get => Theme.Borders;
        set { Theme.Borders = value; ApplyTheme(); }
    }

    public bool IsCustom => Theme.Name == "Custom";

    private static string Normalize(string value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        var v = value.Trim();
        if (!v.StartsWith('#')) v = "#" + v;
        try
        {
            _ = (Color)ColorConverter.ConvertFromString(v);
            return v.Length switch
            {
                7 or 9 => v,
                _ => fallback
            };
        }
        catch
        {
            return fallback;
        }
    }

    private void ApplyCustom()
    {
        if (Theme.Name != "Custom")
        {
            Theme.Name = "Custom";
            OnPropertyChanged(nameof(SelectedTheme));
        }

        ApplyTheme();
        OnPropertyChanged(nameof(IsCustom));
    }

    private void ApplyTheme()
    {
        App.ApplyTheme();
        App.Settings.Save();
        RaiseAll();
    }

    private void RaiseAll()
    {
        OnPropertyChanged(nameof(SelectedTheme));
        OnPropertyChanged(nameof(WindowBackground));
        OnPropertyChanged(nameof(SidebarColor));
        OnPropertyChanged(nameof(CardColor));
        OnPropertyChanged(nameof(CardHoverColor));
        OnPropertyChanged(nameof(Accent));
        OnPropertyChanged(nameof(Accent2));
        OnPropertyChanged(nameof(TextColor));
        OnPropertyChanged(nameof(TextSecondaryColor));
        OnPropertyChanged(nameof(CardOpacity));
        OnPropertyChanged(nameof(CornerRadius));
        OnPropertyChanged(nameof(Animations));
        OnPropertyChanged(nameof(Blur));
        OnPropertyChanged(nameof(Shadows));
        OnPropertyChanged(nameof(Borders));
        OnPropertyChanged(nameof(IsCustom));
    }

    public void Attach() => RaiseAll();
    public void Detach() { }
}

public sealed record ThemeOption(string Id, string Title, string Hint);

public class WallpapersViewModel : ViewModelBase
{
    private bool _weInstalled;
    private string _weStatus = "Проверка...";

    public WallpapersViewModel()
    {
        Refresh = new RelayCommand(Detect);
        OpenWallpaperEngine = new RelayCommand(() =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics
                    .ProcessStartInfo("wallpaper32.exe")
                    { UseShellExecute = true });
            }
            catch
            {
                System.Diagnostics.Process.Start(new System.Diagnostics
                    .ProcessStartInfo("steam://rungameid/431960")
                    { UseShellExecute = true });
            }
        });
        OpenPersonalization = new RelayCommand(() =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics
                    .ProcessStartInfo("ms-settings:personalization")
                    { UseShellExecute = true });
            }
            catch { }
        });
    }

    public string Heading => "Обои";
    public string Subheading => "Совместимость с Wallpaper Engine";
    public string CompatibilityNote =>
        "NEXUS дополняет Wallpaper Engine и не заменяет его: не изменяет " +
        "и не удаляет файлы обоев, не останавливает Wallpaper Engine и " +
        "не создаёт непрозрачных полноэкранных окон поверх живых обоев.";

    public bool WallpaperEngineInstalled => _weInstalled;
    public string WallpaperEngineStatus => _weStatus;

    public RelayCommand Refresh { get; }
    public RelayCommand OpenWallpaperEngine { get; }
    public RelayCommand OpenPersonalization { get; }

    public void Detect()
    {
        _weInstalled = false;

        foreach (var name in new[] { "wallpaper32", "wallpaper64" })
        {
            try
            {
                if (System.Diagnostics.Process.GetProcessesByName(name).Length > 0)
                {
                    _weInstalled = true;
                    break;
                }
            }
            catch { }
        }

        if (!_weInstalled)
        {
            string[] candidates =
            {
                Environment.ExpandEnvironmentVariables(
                    @"%ProgramFiles%\Wallpaper Engine\wallpaper32.exe"),
                Environment.ExpandEnvironmentVariables(
                    @"%ProgramFiles(x86)%\Wallpaper Engine\wallpaper32.exe"),
                Environment.ExpandEnvironmentVariables(
                    @"%ProgramFiles(x86)%\Steam\steamapps\common" +
                    @"\wallpaper_engine\wallpaper32.exe"),
                Environment.ExpandEnvironmentVariables(
                    @"%ProgramFiles%\Steam\steamapps\common" +
                    @"\wallpaper_engine\wallpaper32.exe")
            };

            _weInstalled = candidates.Any(System.IO.File.Exists);
        }

        _weStatus = _weInstalled
            ? "Wallpaper Engine найден — NEXUS работает рядом с ним."
            : "Wallpaper Engine не обнаружен. NEXUS готов к запуску, " +
              "когда вы его установите.";

        OnPropertyChanged(nameof(WallpaperEngineInstalled));
        OnPropertyChanged(nameof(WallpaperEngineStatus));
    }

    public void Attach() => Detect();
    public void Detach() { }
}
