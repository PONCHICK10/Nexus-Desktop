using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NexusDesktop.Models;

public enum MediaSourceMode
{
    Auto = 0,
    SpotifyPriority = 1,
    YandexPriority = 2,
    SpecificSession = 3
}

public static class WidgetTypes
{
    public const string Clock = "clock";
    public const string Music = "music";
    public const string Audio = "audio";
    public const string System = "system";
    public const string Notes = "notes";
    public const string QuickLaunch = "quicklaunch";
    public const string Network = "network";

    public static readonly string[] All =
    {
        Clock, Music, Audio, System, Notes, QuickLaunch, Network
    };
}

public static class ProfileNames
{
    public const string Normal = "Обычный";
    public const string Game = "Игровой";
    public const string Work = "Рабочий";
    public const string Music = "Музыкальный";
    public const string Minimal = "Минималистичный";
    public const string Custom = "Пользовательский";
}

/// <summary>Type-specific widget options stored as raw JSON values.</summary>
public static class OptionExtensions
{
    public static T Get<T>(this Dictionary<string, JsonElement> options,
        string key, T fallback)
    {
        if (options.TryGetValue(key, out var element))
        {
            try
            {
                var value = JsonSerializer.Deserialize<T>(element.GetRawText());
                if (value is not null) return value;
            }
            catch { }
        }

        return fallback;
    }

    public static void Set<T>(this Dictionary<string, JsonElement> options,
        string key, T value)
    {
        options[key] = JsonSerializer.SerializeToElement(value);
    }
}

/// <summary>Small geometry helpers shared by widgets and layout code.</summary>
public static class GeometryHelper
{
    public static double Clamp(double value, double min, double max)
        => Math.Max(min, Math.Min(max, value));

    /// <summary>Keeps a rectangle inside the given screen area.</summary>
    public static (double X, double Y) ClampToArea(double x, double y,
        double width, double height, double areaX, double areaY,
        double areaWidth, double areaHeight)
    {
        var nx = Clamp(x, areaX, Math.Max(areaX, areaX + areaWidth - width));
        var ny = Clamp(y, areaY, Math.Max(areaY, areaY + areaHeight - height));
        return (nx, ny);
    }

    public static bool IsOutsideArea(double x, double y,
        double width, double height, double areaX, double areaY,
        double areaWidth, double areaHeight)
    {
        return x + width < areaX || y + height < areaY ||
               x > areaX + areaWidth || y > areaY + areaHeight;
    }

    public static double Snap(double value, double grid)
    {
        if (grid <= 0) return value;
        return Math.Round(value / grid) * grid;
    }
}

public static class HotkeyParser
{
    public const int ModAlt = 0x0001;
    public const int ModControl = 0x0002;
    public const int ModShift = 0x0004;
    public const int ModWin = 0x0008;
    public const int ModNoRepeat = 0x4000;

    /// <summary>
    /// Parses "Ctrl+Alt+E" style strings into modifiers + virtual key code.
    /// Returns false when the string cannot be parsed.
    /// </summary>
    public static bool TryParse(string? text, out int modifiers, out int vk)
    {
        modifiers = 0;
        vk = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var parts = text.Split('+',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;

        for (int i = 0; i < parts.Length; i++)
        {
            var part = parts[i].ToLowerInvariant();
            bool last = i == parts.Length - 1;

            if (!last)
            {
                switch (part)
                {
                    case "ctrl" or "control": modifiers |= ModControl; continue;
                    case "alt": modifiers |= ModAlt; continue;
                    case "shift": modifiers |= ModShift; continue;
                    case "win" or "meta": modifiers |= ModWin; continue;
                    default: return false;
                }
            }

            if (part is "ctrl" or "control" or "alt" or "shift" or "win" or "meta")
                return false;

            if (part.Length == 1)
            {
                var c = char.ToUpperInvariant(part[0]);
                if (c is >= 'A' and <= 'Z' or >= '0' and <= '9')
                {
                    vk = c;
                    continue;
                }
            }

            if (part.StartsWith("f") &&
                int.TryParse(part[1..], out var fn) && fn is >= 1 and <= 24)
            {
                vk = 0x70 + (fn - 1); // VK_F1 = 0x70
                continue;
            }

            switch (part)
            {
                case "space": vk = 0x20; break;
                case "esc" or "escape": vk = 0x1B; break;
                case "tab": vk = 0x09; break;
                case "home": vk = 0x24; break;
                case "end": vk = 0x23; break;
                default: return false;
            }
        }

        return vk != 0;
    }

    public static string Format(int modifiers, int vk)
    {
        var parts = new List<string>();
        if ((modifiers & ModControl) != 0) parts.Add("Ctrl");
        if ((modifiers & ModAlt) != 0) parts.Add("Alt");
        if ((modifiers & ModShift) != 0) parts.Add("Shift");
        if ((modifiers & ModWin) != 0) parts.Add("Win");
        parts.Add(KeyName(vk));
        return string.Join("+", parts);
    }

    private static string KeyName(int vk)
    {
        if (vk is >= 'A' and <= 'Z' or >= '0' and <= '9')
            return ((char)vk).ToString();

        if (vk is >= 0x70 and <= 0x87)
            return "F" + (vk - 0x70 + 1);

        return vk switch
        {
            0x20 => "Space",
            0x1B => "Esc",
            0x09 => "Tab",
            0x24 => "Home",
            0x23 => "End",
            _ => vk.ToString("X")
        };
    }
}

public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // WindowPlacement uses NaN for "position not set" — allow the
        // named floating point literals so (de)serialization never throws.
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };
}
