using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using NexusDesktop.Models;

namespace NexusDesktop.Services;

/// <summary>
/// Applies visual themes at runtime without restarting the application.
/// </summary>
public sealed class ThemeService
{
    private ResourceDictionary? _applied;

    public static readonly (string Id, string Title, string Hint)[] Themes =
    {
        ("Crimson", "Crimson", "Чёрный и красный — фирменный стиль NEXUS"),
        ("LiquidGlass", "Liquid Glass", "Прозрачное стекло с размытием"),
        ("FluentDark", "Fluent Dark", "Тёмный стиль Windows 11"),
        ("FluentLight", "Fluent Light", "Светлый стиль Windows 11"),
        ("Minimal", "Minimal", "Сдержанное минималистичное оформление"),
        ("Oled", "OLED", "Максимально чёрный фон"),
        ("Neon", "Neon", "Неоновые акценты"),
        ("Custom", "Custom", "Пользовательская цветовая схема")
    };

    public event Action? ThemeChanged;

    public void Apply(Application app, ThemeSettings settings)
    {
        var dictionary = settings.Name switch
        {
            "Custom" => BuildCustom(settings),
            _ => LoadBuiltin(settings.Name)
        };

        ApplyOpacity(dictionary, settings);
        ApplyRadius(dictionary, settings);

        var merged = app.Resources.MergedDictionaries;

        if (_applied is not null)
        {
            int index = merged.IndexOf(_applied);
            if (index >= 0) merged[index] = dictionary;
            else merged.Add(dictionary);
        }
        else
        {
            merged.Add(dictionary);
        }

        _applied = dictionary;
        ThemeChanged?.Invoke();
    }

    private static ResourceDictionary LoadBuiltin(string name)
    {
        try
        {
            return new ResourceDictionary
            {
                Source = new Uri(
                    $"pack://application:,,,/Themes/{name}.xaml",
                    UriKind.Absolute)
            };
        }
        catch
        {
            return new ResourceDictionary
            {
                Source = new Uri(
                    "pack://application:,,,/Themes/Crimson.xaml",
                    UriKind.Absolute)
            };
        }
    }

    private static void ApplyOpacity(ResourceDictionary dict,
        ThemeSettings settings)
    {
        if (settings.CardOpacity >= 0.999) return;

        foreach (var key in new[]
                 {
                     "Brush.Card", "Brush.Sidebar", "Brush.ControlBg"
                 })
        {
            if (dict[key] is SolidColorBrush brush &&
                brush.Color.A == 255)
            {
                var color = brush.Color;
                color.A = (byte)Math.Clamp(settings.CardOpacity * 255, 1, 255);
                dict[key] = new SolidColorBrush(color);
            }
        }
    }

    private static void ApplyRadius(ResourceDictionary dict,
        ThemeSettings settings)
    {
        var radius = new CornerRadius(settings.CornerRadius);
        dict["CornerRadius.Window"] = radius;
        dict["CornerRadius.Card"] =
            new CornerRadius(Math.Max(4, settings.CornerRadius - 2));
        dict["CornerRadius.Button"] =
            new CornerRadius(Math.Max(4, settings.CornerRadius - 6));
        dict["CornerRadius.Input"] =
            new CornerRadius(Math.Max(4, settings.CornerRadius - 8));
    }

    /// <summary>Builds a resource dictionary from user selected colours.</summary>
    public static ResourceDictionary BuildCustom(ThemeSettings s)
    {
        var dict = new ResourceDictionary();

        void Color(string key, string hex)
        {
            try
            {
                var color = (Color)ColorConverter.ConvertFromString(hex);
                dict[key] = new SolidColorBrush(color);
            }
            catch
            {
                dict[key] = Brushes.Black;
            }
        }

        Color("Brush.WindowBackground", s.WindowBackground);
        Color("Brush.Sidebar", s.Sidebar);
        Color("Brush.Card", s.Card);
        Color("Brush.CardHover", s.CardHover);
        Color("Brush.Accent", s.Accent);
        Color("Brush.Accent2", s.Accent2);
        Color("Brush.Text", s.Text);
        Color("Brush.TextSecondary", s.TextSecondary);
        Color("Brush.TextDisabled", s.TextDisabled);

        // Derived brushes
        Color("Brush.Border", "#54FFFFFF");
        Color("Brush.ControlBg", "#303039");
        Color("Brush.ControlBgHover", "#3A3A46");
        Color("Brush.ControlPressed", "#454553");
        Color("Brush.TitleBar", s.WindowBackground);
        Color("Brush.Overlay", "#E60D0D10");
        Color("Brush.SliderTrack", "#33FFFFFF");
        Color("Brush.SliderProgress", "#E5E7EB");
        Color("Brush.SliderThumb", "#E5E7EB");
        Color("Brush.InputBg", "#303039");
        Color("Brush.InputBorder", "#5AFFFFFF");
        Color("Brush.ToggleBackground", "#3A3A46");
        Color("Brush.SidebarHover", "#1E1E24");
        Color("Brush.NavActive", "#2A1512");
        Color("Brush.Danger", "#FF5C52");
        Color("Brush.Success", "#3DDC84");
        Color("Brush.OverlayDim", "#99000000");

        // Цвет текста/бегунка на акценте зависит от яркости акцента,
        // иначе на светлом акценте белый текст становится нечитаемым.
        var accentLum = Luminance(s.Accent);
        var onAccent = accentLum > 0.4 ? "#101010" : "#FFFFFF";
        Color("Brush.AccentHover", s.Accent2);
        Color("Brush.AccentText", onAccent);
        Color("Brush.ToggleThumb", onAccent);
        Color("Brush.FocusBorder", s.Accent2);

        dict["CornerRadius.Window"] = new CornerRadius(s.CornerRadius);
        dict["CornerRadius.Card"] =
            new CornerRadius(Math.Max(4, s.CornerRadius - 2));
        dict["CornerRadius.Button"] =
            new CornerRadius(Math.Max(4, s.CornerRadius - 6));
        dict["CornerRadius.Input"] =
            new CornerRadius(Math.Max(4, s.CornerRadius - 8));

        dict["ThemeName"] = "Custom";
        dict["ThemeIsDark"] = IsDark(s.WindowBackground);

        return dict;
    }

    /// <summary>Относительная яркость цвета (WCAG, 0..1).</summary>
    private static double Luminance(string hex)
    {
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            static double F(double v)
            {
                v /= 255.0;
                return v <= 0.03928 ? v / 12.92
                    : Math.Pow((v + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * F(c.R) + 0.7152 * F(c.G) + 0.0722 * F(c.B);
        }
        catch
        {
            return 0;
        }
    }

    private static bool IsDark(string hex)
    {
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            return (c.R * 299 + c.G * 587 + c.B * 114) / 1000 < 128;
        }
        catch
        {
            return true;
        }
    }
}
