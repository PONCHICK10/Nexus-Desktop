using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace NexusDesktop.Helpers;

/// <summary>Matches an integer against a ConverterParameter (radio state).</summary>
public sealed class IntEqualsConverter : IValueConverter
{
    public static readonly IntEqualsConverter Instance = new();

    public object Convert(object? value, Type targetType,
        object? parameter, CultureInfo culture)
    {
        if (value is int current && parameter is string text &&
            int.TryParse(text, out int expected))
        {
            return current == expected;
        }

        return false;
    }

    public object ConvertBack(object? value, Type targetType,
        object? parameter, CultureInfo culture)
    {
        if (value is true && parameter is string text &&
            int.TryParse(text, out int expected))
        {
            return expected;
        }

        return DependencyProperty.UnsetValue;
    }
}
