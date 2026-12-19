using System;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using NexusDesktop.Models;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Widgets;

/// <summary>
/// Base view-model shared by every widget view: typed access to the
/// instance options plus brushes derived from the widget appearance.
/// </summary>
public abstract class WidgetViewModelBase : ViewModelBase
{
    protected WidgetViewModelBase(WidgetInstance instance)
    {
        Instance = instance;
    }

    public WidgetInstance Instance { get; }

    /// <summary>Raised when an option changes (views refresh themselves).</summary>
    public event Action? OptionsChanged;

    public T Opt<T>(string key, T fallback) =>
        Instance.Options.Get(key, fallback);

    public void SetOpt<T>(string key, T value)
    {
        Instance.Options.Set(key, value);
        OptionsChanged?.Invoke();
        OnPropertyChanged(nameof(TextBrush));
    }

    public void NotifyOptionsChanged()
    {
        OptionsChanged?.Invoke();
        OnPropertyChanged(nameof(TextBrush));
        OnPropertyChanged(nameof(AccentBrush));
    }

    // Appearance helpers ------------------------------------------------

    private static Color ParseColor(string value, Color fallback)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(value);
        }
        catch
        {
            return fallback;
        }
    }

    public Color TextColor =>
        ParseColor(Instance.TextColor, Colors.White);

    /// <summary>
    /// Акцент виджета: явный цвет из настроек либо (пусто) акцент
    /// текущей темы — новые виджеты не наследуют красный Crimson.
    /// </summary>
    public Color AccentColor =>
        ParseColor(Instance.AccentColor, ThemeAccent());

    /// <summary>Контрастный текст поверх AccentBrush (чёрный/белый).</summary>
    public Brush AccentForegroundBrush
    {
        get
        {
            var c = AccentColor;
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            static double S(double v) => v <= 0.03928
                ? v / 12.92
                : Math.Pow((v + 0.055) / 1.055, 2.4);
            double luminance = 0.2126 * S(r) + 0.7152 * S(g) +
                               0.0722 * S(b);
            return luminance > 0.45 ? Brushes.Black : Brushes.White;
        }
    }

    /// <summary>Акцент текущей темы (fallback — Crimson только если
    /// ресурс темы недоступен).</summary>
    protected static Color ThemeAccent()
    {
        try
        {
            if (Application.Current?.TryFindResource("Brush.Accent")
                is SolidColorBrush brush)
                return brush.Color;
        }
        catch
        {
            // Ресурс недоступен — используем последний fallback.
        }

        return Color.FromRgb(0xFF, 0x28, 0x1B);
    }

    public Brush TextBrush => new SolidColorBrush(TextColor);

    public Brush AccentBrush => new SolidColorBrush(AccentColor);

    public double FontSize => Instance.FontSize;

    /// <summary>Background opacity combined with the instance alpha.</summary>
    public double BackgroundOpacity => Instance.BackgroundOpacity;
}
