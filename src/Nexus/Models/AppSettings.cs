using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NexusDesktop.Models;

public class WidgetInstance
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Type { get; set; } = WidgetTypes.Clock;
    public string Name { get; set; } = "Виджет";

    // Geometry, DIPs relative to the virtual screen origin.
    public double X { get; set; } = 40;
    public double Y { get; set; } = 40;
    public double Width { get; set; } = 260;
    public double Height { get; set; } = 130;
    public int Monitor { get; set; }
    public double Scale { get; set; } = 1.0;

    // Appearance
    public string BackgroundColor { get; set; } = "#E6141419";
    public string TextColor { get; set; } = "#FFFFFFFF";

    /// <summary>
    /// Акцент виджета. Пусто = цвет акцента текущей темы (0.2.2:
    /// новые виджеты не наследуют красный Crimson).
    /// </summary>
    public string AccentColor { get; set; } = "";
    public double FontSize { get; set; } = 14;
    public double CornerRadius { get; set; } = 14;
    public double BackgroundOpacity { get; set; } = 1.0;
    public bool Shadow { get; set; } = true;
    public bool Border { get; set; }
    public bool ShowTitle { get; set; }
    public bool TransparentBackground { get; set; }

    // Behaviour
    public bool Locked { get; set; }
    public bool ClickThrough { get; set; }
    public bool Topmost { get; set; }
    public bool Visible { get; set; } = true;

    /// <summary>
    /// Виджет отключён в диагностике/режиме восстановления: остаётся
    /// в настройках, но не создаётся при запуске.
    /// </summary>
    public bool Disabled { get; set; }

    // Type-specific options (seconds, columns, adapter name, ...)
    public Dictionary<string, JsonElement> Options { get; set; } = new();

    [JsonIgnore]
    public bool Editable => !Locked;

    /// <summary>Localized widget type title for lists.</summary>
    [JsonIgnore]
    public string TypeTitle =>
        Widgets.WidgetRegistry.Find(Type)?.Title ?? Type;

    public WidgetInstance Clone()
    {
        var json = JsonSerializer.Serialize(this, JsonDefaults.Options);
        var copy = JsonSerializer.Deserialize<WidgetInstance>(json, JsonDefaults.Options)
                   ?? new WidgetInstance();
        copy.Id = Guid.NewGuid().ToString("N");
        return copy;
    }
}

public class WindowPlacement
{
    public double X { get; set; } = double.NaN;
    public double Y { get; set; } = double.NaN;
    public double Width { get; set; } = 940;
    public double Height { get; set; } = 620;
    public bool Maximized { get; set; }

    public bool HasPosition =>
        !double.IsNaN(X) && !double.IsNaN(Y);
}

public class MiniPlayerSettings
{
    public bool Enabled { get; set; } = true;
    public double OffsetX { get; set; } = 135;
    public double OffsetY { get; set; }
    public double Width { get; set; } = 340;
    public double Height { get; set; } = 44;
    public double CoverSize { get; set; } = 36;
    public double FontSize { get; set; } = 13;
    public bool ShowArtist { get; set; } = true;
    public bool ShowCover { get; set; } = true;
    public bool ShowButtons { get; set; } = true;
    public bool ShowProgress { get; set; } = true;
    public bool Marquee { get; set; } = true;
    public bool HideWhenNoMusic { get; set; } = true;
    public int HideAfterPauseSeconds { get; set; }
    public bool CompactMode { get; set; }

    public void Reset()
    {
        Enabled = true;
        OffsetX = 135;
        OffsetY = 0;
        Width = 340;
        Height = 44;
        CoverSize = 36;
        FontSize = 13;
        ShowArtist = true;
        ShowCover = true;
        ShowButtons = true;
        ShowProgress = true;
        Marquee = true;
        HideWhenNoMusic = true;
        HideAfterPauseSeconds = 0;
        CompactMode = false;
    }
}

public class AudioSettings
{
    public string? DeviceAId { get; set; }
    public string? DeviceBId { get; set; }
    public string? DeviceAName { get; set; }
    public string? DeviceBName { get; set; }
    public bool ShowTrayIcon { get; set; } = true;
    public bool SwitchToast { get; set; } = true;
}

/// <summary>
/// Параметры независимого сбора системных показателей.
/// </summary>
public class SystemMonitorSettings
{
    /// <summary>Интервал сбора по умолчанию — 2 секунды.</summary>
    public int IntervalMs { get; set; } = 2000;

    public bool GpuEnabled { get; set; } = true;
    public bool TemperatureEnabled { get; set; } = true;
    public bool DiskEnabled { get; set; } = true;
    public bool NetworkEnabled { get; set; } = true;

    public void Reset()
    {
        IntervalMs = 2000;
        GpuEnabled = true;
        TemperatureEnabled = true;
        DiskEnabled = true;
        NetworkEnabled = true;
    }
}

public class HotkeySettings
{
    public string EditDesktop { get; set; } = "Ctrl+Alt+E";
    public string SwitchAudio { get; set; } = "Ctrl+Alt+S";
    public string ToggleWidgets { get; set; } = "Ctrl+Alt+W";
    public string ToggleMiniPlayer { get; set; } = "Ctrl+Alt+M";
    public string OpenNexus { get; set; } = "Ctrl+Alt+N";

    public IEnumerable<(string Id, string Action, string Binding)> All()
    {
        yield return ("edit", "Режим редактирования рабочего стола", EditDesktop);
        yield return ("audio", "Переключить аудиоустройство", SwitchAudio);
        yield return ("widgets", "Показать / скрыть виджеты", ToggleWidgets);
        yield return ("miniplayer", "Показать / скрыть мини-плеер", ToggleMiniPlayer);
        yield return ("open", "Открыть NEXUS", OpenNexus);
    }

    public string Get(string id) => id switch
    {
        "edit" => EditDesktop,
        "audio" => SwitchAudio,
        "widgets" => ToggleWidgets,
        "miniplayer" => ToggleMiniPlayer,
        "open" => OpenNexus,
        _ => ""
    };

    public void Set(string id, string value)
    {
        switch (id)
        {
            case "edit": EditDesktop = value; break;
            case "audio": SwitchAudio = value; break;
            case "widgets": ToggleWidgets = value; break;
            case "miniplayer": ToggleMiniPlayer = value; break;
            case "open": OpenNexus = value; break;
        }
    }

    public void ResetDefaults()
    {
        EditDesktop = "Ctrl+Alt+E";
        SwitchAudio = "Ctrl+Alt+S";
        ToggleWidgets = "Ctrl+Alt+W";
        ToggleMiniPlayer = "Ctrl+Alt+M";
        OpenNexus = "Ctrl+Alt+N";
    }
}

public class ThemeSettings
{
    public string Name { get; set; } = "Crimson";

    // Custom theme colours (used when Name == "Custom")
    public string WindowBackground { get; set; } = "#0D0D10";
    public string Sidebar { get; set; } = "#131316";
    public string Card { get; set; } = "#1B1B20";
    public string CardHover { get; set; } = "#24242A";
    public string Accent { get; set; } = "#FF281B";
    public string Accent2 { get; set; } = "#FF493F";
    public string Text { get; set; } = "#FFFFFF";
    public string TextSecondary { get; set; } = "#A5A5B0";
    public string TextDisabled { get; set; } = "#707078";

    public double CardOpacity { get; set; } = 1.0;
    public double CornerRadius { get; set; } = 16;
    public bool Animations { get; set; } = true;
    public bool Blur { get; set; } = true;
    public bool Shadows { get; set; } = true;
    public bool Borders { get; set; } = true;

    public void ResetToCrimson()
    {
        Name = "Crimson";
        WindowBackground = "#0D0D10";
        Sidebar = "#131316";
        Card = "#1B1B20";
        CardHover = "#24242A";
        Accent = "#FF281B";
        Accent2 = "#FF493F";
        Text = "#FFFFFF";
        TextSecondary = "#A5A5B0";
        TextDisabled = "#707078";
        CardOpacity = 1.0;
        CornerRadius = 16;
        Animations = true;
        Blur = true;
        Shadows = true;
        Borders = true;
    }
}

public class AppSettings
{
    public int Version { get; set; } = 2;

    public WindowPlacement MainWindow { get; set; } = new();
    public ThemeSettings Theme { get; set; } = new();
    public List<WidgetInstance> Widgets { get; set; } = new();
    public MiniPlayerSettings MiniPlayer { get; set; } = new();
    public AudioSettings Audio { get; set; } = new();
    public HotkeySettings Hotkeys { get; set; } = new();

    public SystemMonitorSettings SystemMonitor { get; set; } = new();

    /// <summary>История цветов ColorPicker (12 последних).</summary>
    public List<string> ColorHistory { get; set; } = new();

    /// <summary>Избранные цвета ColorPicker (12).</summary>
    public List<string> ColorFavorites { get; set; } = new();

    public bool AutoStart { get; set; }
    public bool TrayAudioIcon { get; set; } = true;
    public bool ToastNotifications { get; set; } = true;
    public bool WidgetsVisible { get; set; } = true;
    public bool EditMode { get; set; }
    public double SnapGrid { get; set; } = 8;

    public string ActiveProfile { get; set; } = ProfileNames.Normal;
    public List<ProfileModel> Profiles { get; set; } = ProfileModel.CreateDefaults();

    public MediaSourceMode MediaSourceMode { get; set; } = MediaSourceMode.Auto;
    public string? MediaSourceId { get; set; }

    public bool GameMode { get; set; }
}

public class ProfileModel
{
    public string Name { get; set; } = "";
    public bool BuiltIn { get; set; }
    public List<WidgetInstance> Widgets { get; set; } = new();
    public ThemeSettings? Theme { get; set; }
    public MiniPlayerSettings? MiniPlayer { get; set; }

    /// <summary>Deep copy; widget ids are regenerated.</summary>
    public ProfileModel Clone()
    {
        var json = JsonSerializer.Serialize(this, JsonDefaults.Options);
        var copy = JsonSerializer.Deserialize<ProfileModel>(json,
            JsonDefaults.Options) ?? new ProfileModel { Name = Name };

        foreach (var widget in copy.Widgets)
            widget.Id = Guid.NewGuid().ToString("N");

        return copy;
    }
    public bool WidgetsVisible { get; set; } = true;

    public static List<ProfileModel> CreateDefaults() => new()
    {
        new() { Name = ProfileNames.Normal, BuiltIn = true },
        new() { Name = ProfileNames.Game, BuiltIn = true },
        new() { Name = ProfileNames.Work, BuiltIn = true },
        new() { Name = ProfileNames.Music, BuiltIn = true },
        new() { Name = ProfileNames.Minimal, BuiltIn = true },
        new() { Name = ProfileNames.Custom, BuiltIn = true }
    };
}

/// <summary>Settings file shape of NEXUS 0.1.0 (used for migration).</summary>
public class LegacySettingsV1
{
    public bool ClockEnabled { get; set; } = true;
    public int ClockX { get; set; } = 30;
    public int ClockY { get; set; } = 30;
}
