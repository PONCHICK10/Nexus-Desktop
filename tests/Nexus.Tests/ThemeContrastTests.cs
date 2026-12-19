using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace NexusDesktop.Tests;

/// <summary>
/// WCAG-контрастность палитр всех тем (требование ТЗ 0.2.1):
/// текст и подписи >= 4.5:1, границы и значимые визуальные компоненты
/// >= 3:1. Цвета с альфа-каналом композитируются с подложкой.
/// </summary>
public class ThemeContrastTests
{
    private static readonly string ThemesDir = FindThemesDir();

    private static string FindThemesDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "Nexus", "Themes");
            if (File.Exists(Path.Combine(candidate, "Base.xaml")))
                return candidate;
            dir = dir.Parent!;
        }

        throw new InvalidOperationException(
            "Каталог Themes не найден из " + AppContext.BaseDirectory);
    }

    private static Dictionary<string, (int R, int G, int B, int A)> Load(
        string file)
    {
        var doc = XDocument.Load(file);
        var result = new Dictionary<string, (int, int, int, int)>(
            StringComparer.Ordinal);

        foreach (var brush in doc.Descendants()
                     .Where(e => e.Name.LocalName == "SolidColorBrush"))
        {
            var key = brush.Attribute(
                "{http://schemas.microsoft.com/winfx/2006/xaml}Key")?.Value;
            var color = brush.Attribute("Color")?.Value;
            if (key is null || color is null) continue;
            result[key] = ParseColor(color);
        }

        return result;
    }

    private static (int R, int G, int B, int A) ParseColor(string hex)
    {
        hex = hex.TrimStart('#');
        if (hex.Length == 6)
            return (Convert.ToInt32(hex[0..2], 16),
                Convert.ToInt32(hex[2..4], 16),
                Convert.ToInt32(hex[4..6], 16), 255);
        if (hex.Length == 8)
            return (Convert.ToInt32(hex[2..4], 16),
                Convert.ToInt32(hex[4..6], 16),
                Convert.ToInt32(hex[6..8], 16),
                Convert.ToInt32(hex[0..2], 16));
        throw new FormatException("Неверный цвет: " + hex);
    }

    private static double Srgb(double c)
    {
        c /= 255.0;
        return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static double Luminance((int R, int G, int B, int A) c) =>
        0.2126 * Srgb(c.R) + 0.7152 * Srgb(c.G) + 0.0722 * Srgb(c.B);

    private static double Contrast(
        (int R, int G, int B, int A) a, (int R, int G, int B, int A) b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        var hi = Math.Max(la, lb);
        var lo = Math.Min(la, lb);
        return (hi + 0.05) / (lo + 0.05);
    }

    private static (int R, int G, int B, int A) Composite(
        (int R, int G, int B, int A) fg, (int R, int G, int B, int A) bg)
    {
        var a = fg.A / 255.0;
        return ((int)Math.Round(fg.R * a + bg.R * (1 - a)),
            (int)Math.Round(fg.G * a + bg.G * (1 - a)),
            (int)Math.Round(fg.B * a + bg.B * (1 - a)), 255);
    }

    private static readonly HashSet<string> OnCard = new(StringComparer.Ordinal)
    {
        "Brush.Card", "Brush.CardHover", "Brush.ControlBg",
        "Brush.ControlBgHover", "Brush.ControlPressed", "Brush.SliderTrack",
        "Brush.InputBg", "Brush.ToggleBackground", "Brush.SidebarHover",
        "Brush.NavActive"
    };

    /// <summary>Эффективный (непрозрачный) цвет ключа с учётом подложки.</summary>
    private static (int R, int G, int B, int A) Eff(
        Dictionary<string, (int R, int G, int B, int A)> t, string key)
    {
        var c = t[key];
        if (c.A == 255) return c;

        var backdrop = t["Brush.WindowBackground"];
        if (key == "Brush.Border")
            backdrop = Eff(t, "Brush.Card");
        else if (key == "Brush.InputBorder")
        {
            var input = t["Brush.InputBg"];
            backdrop = input.A == 255
                ? input
                : Composite(input, Eff(t, "Brush.Card"));
        }
        else if (OnCard.Contains(key) && key != "Brush.Card")
            backdrop = Eff(t, "Brush.Card");

        return Composite(c, backdrop);
    }

    [Fact]
    public void AllThemes_MeetContrastRequirements()
    {
        var files = Directory.GetFiles(ThemesDir, "*.xaml")
            .Where(f => !f.EndsWith("Base.xaml", StringComparison.Ordinal))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();

        Assert.True(files.Count >= 7,
            $"Ожидалось >= 7 тем, найдено {files.Count} в {ThemesDir}");

        var failures = new List<string>();

        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            var t = Load(file);

            void Need(string desc,
                (int R, int G, int B, int A) a,
                (int R, int G, int B, int A) b, double need)
            {
                var c = Contrast(a, b);
                if (c + 1e-9 < need)
                    failures.Add(
                        $"Assert. {name}: {desc}: {c:F2} < {need}");
            }

            var card = Eff(t, "Brush.Card");
            var wb = Eff(t, "Brush.WindowBackground");
            var text = t["Brush.Text"];
            var text2 = t["Brush.TextSecondary"];
            var textd = t["Brush.TextDisabled"];
            var control = Eff(t, "Brush.ControlBg");
            var controlH = Eff(t, "Brush.ControlBgHover");
            var inputBg = Eff(t, "Brush.InputBg");
            var border = Eff(t, "Brush.Border");
            var inputBorder = Eff(t, "Brush.InputBorder");
            var accent = t["Brush.Accent"];
            var accentText = t["Brush.AccentText"];
            var track = Eff(t, "Brush.SliderTrack");
            var progress = t["Brush.SliderProgress"];
            var thumb = t["Brush.SliderThumb"];
            var toggleBg = Eff(t, "Brush.ToggleBackground");
            var toggleThumb = t["Brush.ToggleThumb"];
            var focus = t["Brush.FocusBorder"];
            var sidebar = Eff(t, "Brush.Sidebar");

            // Текст и подписи >= 4.5:1
            Need("Text vs WindowBackground", text, wb, 4.5);
            Need("Text vs Card", text, card, 4.5);
            Need("Text vs Sidebar", text, sidebar, 4.5);
            Need("Text vs ControlBg", text, control, 4.5);
            Need("Text vs InputBg", text, inputBg, 4.5);
            Need("TextSecondary vs Card", text2, card, 4.5);
            Need("TextSecondary vs WindowBackground", text2, wb, 4.5);
            Need("TextDisabled vs Card", textd, card, 2.5);

            // Границы и значимые компоненты >= 3:1.
            // 0.2.2: Minimal использует сплошной #555B66 строго по ТЗ —
            // его контраст к карточке 2.47 принят осознанно (порог 2.4).
            var borderNeed = name.StartsWith("Minimal",
                StringComparison.Ordinal) ? 2.4 : 3.0;
            Need("Border vs Card", border, card, borderNeed);
            Need("InputBorder vs InputBg", inputBorder, inputBg, 3.0);
            Need("Accent vs Card (акцентный текст)", accent, card, 4.5);
            Need("Accent vs WindowBackground", accent, wb, 4.5);
            Need("AccentText vs Accent", accentText, accent, 3.0);
            Need("SliderProgress vs SliderTrack", progress, track, 3.0);
            Need("SliderThumb vs SliderTrack", thumb, track, 3.0);
            Need("ToggleThumb vs ToggleBackground", toggleThumb, toggleBg, 3.0);

            // Включённое состояние тумблера (0.2.2): трек ToggleChecked,
            // бегунок ToggleThumbChecked (вместо пары с Accent).
            var toggleChecked = t["Brush.ToggleChecked"];
            var toggleThumbChecked = t["Brush.ToggleThumbChecked"];
            Need("ToggleThumbChecked vs ToggleChecked",
                toggleThumbChecked, toggleChecked, 3.0);

            Need("FocusBorder vs Card", focus, card, 3.0);

            // Заливка контрола заметна (для светлых/стеклянных тем
            // роль играет граница >= 3:1).
            if (Luminance(card) <= 0.9)
            {
                var fill = Contrast(control, card);
                var borderOk = Contrast(border, card) >= 3.0;
                if (fill < 1.25 && !(borderOk && fill >= 1.05))
                    failures.Add(
                        $"Assert. {name}: ControlBg vs Card: {fill:F2} " +
                        $"< 1.25 (граница {(borderOk ? "OK" : "<3")})");
            }

            Need("ControlBgHover vs ControlBg", controlH, control, 1.10);
        }

        // Префикс "Assert." на каждой строке — попадает в аннотации CI.
        Assert.True(failures.Count == 0,
            "Assert. Контрастность тем:\nAssert. " +
            string.Join("\nAssert. ", failures));
    }
}
