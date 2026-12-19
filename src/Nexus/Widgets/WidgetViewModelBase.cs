using System;
using System.Text.Json;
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

    public Color AccentColor =>
        ParseColor(Instance.AccentColor,
            Color.FromRgb(0xFF, 0x28, 0x1B));

    public Brush TextBrush => new SolidColorBrush(TextColor);

    public Brush AccentBrush => new SolidColorBrush(AccentColor);

    public double FontSize => Instance.FontSize;

    /// <summary>Background opacity combined with the instance alpha.</summary>
    public double BackgroundOpacity => Instance.BackgroundOpacity;
}
