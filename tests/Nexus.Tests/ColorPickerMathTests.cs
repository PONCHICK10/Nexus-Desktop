using System;
using NexusDesktop.Views;
using Xunit;

namespace NexusDesktop.Tests;

/// <summary>
/// ТЗ 0.2.2 П5: корректность преобразований RGB ↔ HSV в
/// графическом выборщике цвета.
/// </summary>
public class ColorPickerMathTests
{
    [Theory]
    [InlineData(255, 0, 0)]     // красный
    [InlineData(0, 255, 0)]     // зелёный
    [InlineData(0, 0, 255)]     // синий
    [InlineData(255, 255, 0)]   // жёлтый
    [InlineData(0, 255, 255)]   // циан
    [InlineData(255, 0, 255)]   // маджента
    [InlineData(18, 18, 20)]    // почти чёрный
    [InlineData(242, 242, 242)] // светло-серый (акцент Minimal)
    [InlineData(123, 77, 210)]  // произвольный
    public void HsvToRgb_ThenRgbToHsv_RoundTrips(byte r, byte g, byte b)
    {
        ColorPickerWindow.RgbToHsv(r, g, b, out double h,
            out double s, out double v);
        ColorPickerWindow.HsvToRgb(h, s, v, out byte r2,
            out byte g2, out byte b2);

        // Допуск на округление каналов при обратном преобразовании.
        Assert.InRange(Math.Abs(r - r2), 0, 2);
        Assert.InRange(Math.Abs(g - g2), 0, 2);
        Assert.InRange(Math.Abs(b - b2), 0, 2);
    }

    [Fact]
    public void HsvToRgb_KnownValues_AreExact()
    {
        ColorPickerWindow.HsvToRgb(0, 1, 1, out byte r,
            out byte g, out byte b);
        Assert.Equal((255, 0, 0), (r, g, b));

        ColorPickerWindow.HsvToRgb(120, 1, 1, out r, out g, out b);
        Assert.Equal((0, 255, 0), (r, g, b));

        ColorPickerWindow.HsvToRgb(240, 1, 1, out r, out g, out b);
        Assert.Equal((0, 0, 255), (r, g, b));

        // Обесцвеченный: S=0 → серая шкала по V.
        ColorPickerWindow.HsvToRgb(300, 0, 0.5, out r, out g, out b);
        Assert.Equal((128, 128, 128), (r, g, b));
    }

    [Fact]
    public void RgbToHsv_PureColors_HaveExpectedHue()
    {
        ColorPickerWindow.RgbToHsv(255, 0, 0, out double h,
            out double s, out double v);
        Assert.Equal(0, h, 1);
        Assert.Equal(1, s, 2);
        Assert.Equal(1, v, 2);

        ColorPickerWindow.RgbToHsv(0, 255, 0, out h, out s, out v);
        Assert.Equal(120, h, 1);

        ColorPickerWindow.RgbToHsv(0, 0, 255, out h, out s, out v);
        Assert.Equal(240, h, 1);
    }
}
