using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NexusDesktop.Interop;
using NexusDesktop.Models;
using NexusDesktop.Services;

namespace NexusDesktop.Views;

/// <summary>
/// Графический выбор цвета (ТЗ 0.2.2 П5): SV-область, радужный hue,
/// alpha 0–100% с шахматкой, предпросмотр «текущий/новый», 12
/// пресетов, история 12, избранное, RGB/HEX, живой предпросмотр,
/// «Применить/Отмена/По умолчанию», пипетка (только по активации,
/// ESC отменяет, ничего не сохраняется на диск и не отправляется
/// в сеть). Окно не переписывает палитру — оно только выбирает
/// значение; применение остаётся за вызывающей стороной.
/// </summary>
public partial class ColorPickerWindow : Window
{
    private static readonly string[] Presets =
    {
        "#FFFFFFFF", "#F2F2F2", "#B8BCC5", "#8A909A",
        "#555B66", "#30333A", "#1B1D21", "#101114",
        "#FFFF281B", "#FFFF6B61", "#FF3DDC84", "#FF4CC2FF"
    };

    private readonly string _originalHex;
    private readonly string _defaultHex;
    private readonly Action<string>? _livePreview;

    private byte _r, _g, _b;
    private byte _a = 255;
    private double _h, _s, _v;

    private bool _draggingSv;
    private bool _draggingHue;
    private bool _svRendered;
    private double _renderedHue = -1;

    private readonly DispatcherTimer _previewDebounce;
    private bool _resultSet;

    private bool _dropperActive;
    private readonly DispatcherTimer _dropperTimer;

    /// <summary>Итоговый цвет (#RRGGBB или #AARRGGBB) после «Применить».</summary>
    public string ResultHex { get; private set; } = "#FFFFFFFF";

    public ColorPickerWindow(string currentHex, string defaultHex,
        Action<string>? livePreview)
    {
        InitializeComponent();

        _originalHex = NormalizeHex(currentHex) ?? "#FFFFFFFF";
        _defaultHex = NormalizeHex(defaultHex) ?? _originalHex;
        _livePreview = livePreview;

        _previewDebounce = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(120)
        };
        _previewDebounce.Tick += (_, _) =>
        {
            _previewDebounce.Stop();
            _livePreview?.Invoke(CurrentHex());
        };

        _dropperTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(30)
        };
        _dropperTimer.Tick += (_, _) => PollDropper();

        PreviewCurrent.Background = BrushFromHex(_originalHex);

        Loaded += (_, _) =>
        {
            ApplyHex(_originalHex, live: false);
            BuildPresets();
            RefreshSwatches();
            RenderHue();
        };

        Closing += (_, _) =>
        {
            // Закрытие крестиком = отмена: возвращаем прежний цвет.
            if (!_resultSet)
            {
                _previewDebounce.Stop();
                _livePreview?.Invoke(_originalHex);
            }
            _dropperTimer.Stop();
        };
    }

    // ------------------------------------------------------------------
    // Цвет: состояние и конвертации
    // ------------------------------------------------------------------

    private string CurrentHex() => _a == 255
        ? $"#{_r:X2}{_g:X2}{_b:X2}"
        : $"#{_a:X2}{_r:X2}{_g:X2}{_b:X2}";

    private static string? NormalizeHex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        var v = hex.Trim();
        if (!v.StartsWith('#')) v = "#" + v;
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(v);
            return c.A == 255
                ? $"#{c.R:X2}{c.G:X2}{c.B:X2}"
                : $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
        }
        catch
        {
            return null;
        }
    }

    private static Color ParseHex(string hex)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }
        catch
        {
            return Colors.White;
        }
    }

    private static Brush BrushFromHex(string hex) =>
        new SolidColorBrush(ParseHex(hex));

    private void ApplyHex(string hex, bool live)
    {
        var c = ParseHex(hex);
        SetRgba(c.R, c.G, c.B, c.A, updateRgbFromHsv: true, live: live);
    }

    /// <summary>Установить цвет; updateRgbFromHsv — пересчитать RGB из HSV.</summary>
    private void SetRgba(byte r, byte g, byte b, byte a,
        bool updateRgbFromHsv, bool live)
    {
        _r = r;
        _g = g;
        _b = b;
        _a = a;

        if (updateRgbFromHsv)
            RgbToHsv(_r, _g, _b, out _h, out _s, out _v);

        SyncUi(live);
    }

    private void SetHsv(double h, double s, double v, bool live)
    {
        _h = Clamp(h, 0, 360);
        _s = Clamp(s, 0, 1);
        _v = Clamp(v, 0, 1);

        HsvToRgb(_h, _s, _v, out _r, out _g, out _b);
        SyncUi(live);
    }

    private void SyncUi(bool live)
    {
        var newColor = Color.FromArgb(_a, _r, _g, _b);

        // Превью «новый»: шахматка + заливка с альфа.
        if (PreviewNew.Child is null)
        {
            PreviewNew.Background =
                TryFindResource("Checkerboard") as Brush
                ?? Brushes.Gray;
            PreviewNew.Child = new Border
            {
                CornerRadius = new CornerRadius(5)
            };
        }

        if (PreviewNew.Child is Border fill)
            fill.Background = new SolidColorBrush(newColor);

        // Поля (без рекурсии: сохраняем фокус, если пользователь печатает).
        if (HexBox is not null && !HexBox.IsKeyboardFocused)
            HexBox.Text = CurrentHex();

        if (RBox is not null && !RBox.IsKeyboardFocused)
            RBox.Text = _r.ToString();
        if (GBox is not null && !GBox.IsKeyboardFocused)
            GBox.Text = _g.ToString();
        if (BBox is not null && !BBox.IsKeyboardFocused)
            BBox.Text = _b.ToString();

        if (HsvText is not null)
            HsvText.Text =
                $"HSV: {Math.Round(_h)}°, {Math.Round(_s * 100)}%, " +
                $"{Math.Round(_v * 100)}%";

        if (AlphaSlider is not null &&
            Math.Abs(AlphaSlider.Value - _a * 100.0 / 255) > 0.5)
            AlphaSlider.Value = _a * 100.0 / 255;
        if (AlphaText is not null)
            AlphaText.Text = $"{Math.Round(_a * 100.0 / 255)}%";

        // Маркеры SV и hue.
        if (SvMarker is not null)
        {
            double x = _s * 260;
            double y = (1 - _v) * 240;
            SvMarker.Margin = new Thickness(x - 7, y - 7, 0, 0);
        }

        if (HueMarker is not null)
            HueMarker.Margin = new Thickness(0, _h / 360.0 * 240 - 2, 0, 0);

        // SV-картинка зависит только от оттенка: перерисовываем при
        // смене hue и при первой загрузке, не на каждый drag S/V.
        if (!_svRendered || Math.Abs(_renderedHue - _h) > 0.05)
        {
            RenderSv();
            _renderedHue = _h;
            _svRendered = true;
        }

        if (live)
        {
            _previewDebounce.Stop();
            _previewDebounce.Start();
        }
    }

    // ------------------------------------------------------------------
    // Рендер SV и hue
    // ------------------------------------------------------------------

    private void RenderSv()
    {
        const int size = 256;
        var bitmap = new WriteableBitmap(size, size, 96, 96,
            PixelFormats.Bgra32, null);
        var pixels = new byte[size * size * 4];

        for (int y = 0; y < size; y++)
        {
            double v = 1.0 - y / (size - 1.0);
            for (int x = 0; x < size; x++)
            {
                double s = x / (size - 1.0);

                // Точная формула HSV → RGB для каждого пикселя.
                HsvToRgb(_h, s, v, out byte rr, out byte gg, out byte bb);

                int i = (y * size + x) * 4;
                pixels[i] = bb;
                pixels[i + 1] = gg;
                pixels[i + 2] = rr;
                pixels[i + 3] = 255;
            }
        }

        bitmap.WritePixels(new Int32Rect(0, 0, size, size), pixels,
            size * 4, 0);
        bitmap.Freeze();
        SvImage.Source = bitmap;
    }

    private void RenderHue()
    {
        const int height = 240;
        const int width = 8;
        var bitmap = new WriteableBitmap(width, height, 96, 96,
            PixelFormats.Bgra32, null);
        var pixels = new byte[width * height * 4];

        for (int y = 0; y < height; y++)
        {
            double hue = y / (height - 1.0) * 360.0;
            HsvToRgb(hue, 1, 1, out byte r, out byte g, out byte b);
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                pixels[i] = b;
                pixels[i + 1] = g;
                pixels[i + 2] = r;
                pixels[i + 3] = 255;
            }
        }

        bitmap.WritePixels(new Int32Rect(0, 0, width, height), pixels,
            width * 4, 0);
        bitmap.Freeze();
        HueImage.Source = bitmap;
    }

    // ------------------------------------------------------------------
    // Мышь: SV и hue
    // ------------------------------------------------------------------

    private void OnSvMouseDown(object sender, MouseButtonEventArgs e)
    {
        _draggingSv = true;
        CaptureMouse();
        UpdateSvFromPoint(e.GetPosition(SvImage));
        e.Handled = true;
    }

    private void OnSvMouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingSv) UpdateSvFromPoint(e.GetPosition(SvImage));
    }

    private void OnSvMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggingSv)
        {
            _draggingSv = false;
            ReleaseMouseCapture();
        }
    }

    private void UpdateSvFromPoint(Point p)
    {
        double s = Clamp(p.X / 260, 0, 1);
        double v = Clamp(1 - p.Y / 240, 0, 1);
        SetHsv(_h, s, v, live: true);
    }

    private void OnHueMouseDown(object sender, MouseButtonEventArgs e)
    {
        _draggingHue = true;
        CaptureMouse();
        UpdateHueFromPoint(e.GetPosition(HueImage));
        e.Handled = true;
    }

    private void OnHueMouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingHue) UpdateHueFromPoint(e.GetPosition(HueImage));
    }

    private void OnHueMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggingHue)
        {
            _draggingHue = false;
            ReleaseMouseCapture();
        }
    }

    private void UpdateHueFromPoint(Point p)
    {
        double h = Clamp(p.Y / 240, 0, 1) * 360.0;
        SetHsv(h, _s, _v, live: true);
    }

    private void OnAlphaChanged(object sender,
        RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded) return;
        byte a = (byte)Math.Round(AlphaSlider.Value / 100.0 * 255);
        if (a == _a) return;
        SetRgba(_r, _g, _b, a, updateRgbFromHsv: false, live: true);
    }

    // ------------------------------------------------------------------
    // Поля HEX / RGB
    // ------------------------------------------------------------------

    private void OnHexLostFocus(object sender, RoutedEventArgs e) =>
        TryApplyHexBox();

    private void OnHexKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            TryApplyHexBox();
            e.Handled = true;
        }
    }

    private void TryApplyHexBox()
    {
        var hex = NormalizeHex(HexBox.Text);
        if (hex is null)
        {
            HexBox.Text = CurrentHex();
            return;
        }

        ApplyHex(hex, live: true);
    }

    private void OnRgbLostFocus(object sender, RoutedEventArgs e)
    {
        if (TryParseByte(RBox.Text, out byte r) &&
            TryParseByte(GBox.Text, out byte g) &&
            TryParseByte(BBox.Text, out byte b))
        {
            SetRgba(r, g, b, _a, updateRgbFromHsv: true, live: true);
        }
        else
        {
            RBox.Text = _r.ToString();
            GBox.Text = _g.ToString();
            BBox.Text = _b.ToString();
        }
    }

    private static bool TryParseByte(string? text, out byte value)
    {
        value = 0;
        return byte.TryParse(text?.Trim(), out value);
    }

    // ------------------------------------------------------------------
    // Пресеты / история / избранное
    // ------------------------------------------------------------------

    private void BuildPresets()
    {
        PresetList.Items.Clear();
        foreach (var hex in Presets)
            PresetList.Items.Add(MakeSwatch(hex, isFavorite: false));
    }

    private void RefreshSwatches()
    {
        HistoryList.Items.Clear();
        var history = App.Settings?.Current?.ColorHistory
                      ?? new List<string>();
        foreach (var hex in history)
            HistoryList.Items.Add(MakeSwatch(hex, isFavorite: false));

        FavoritesList.Items.Clear();
        var favorites = App.Settings?.Current?.ColorFavorites
                        ?? new List<string>();
        foreach (var hex in favorites)
            FavoritesList.Items.Add(MakeSwatch(hex, isFavorite: true));
    }

    private Button MakeSwatch(string hex, bool isFavorite)
    {
        var button = new Button
        {
            Style = (Style)FindResource("Swatch"),
            Background = BrushFromHex(hex),
            Tag = hex,
            ToolTip = isFavorite
                ? hex + " (ПКМ — удалить из избранного)"
                : hex
        };

        button.Click += (_, _) => ApplyHex(hex, live: true);

        if (isFavorite)
        {
            button.MouseRightButtonUp += (_, _) =>
            {
                var favorites = App.Settings.Current.ColorFavorites;
                favorites.Remove(hex);
                App.Settings.Save();
                RefreshSwatches();
            };
        }

        return button;
    }

    private void OnAddFavorite(object sender, RoutedEventArgs e)
    {
        var favorites = App.Settings.Current.ColorFavorites;
        var hex = CurrentHex();
        favorites.Remove(hex);
        favorites.Insert(0, hex);
        while (favorites.Count > 12)
            favorites.RemoveAt(favorites.Count - 1);

        App.Settings.Save();
        RefreshSwatches();
    }

    private void PushHistory(string hex)
    {
        var history = App.Settings.Current.ColorHistory;
        history.Remove(hex);
        history.Insert(0, hex);
        while (history.Count > 12)
            history.RemoveAt(history.Count - 1);

        App.Settings.Save();
    }

    // ------------------------------------------------------------------
    // Действия
    // ------------------------------------------------------------------

    private void OnApply(object sender, RoutedEventArgs e)
    {
        _previewDebounce.Stop();
        var hex = CurrentHex();
        _livePreview?.Invoke(hex);
        PushHistory(hex);
        ResultHex = hex;
        _resultSet = true;
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        _previewDebounce.Stop();
        _livePreview?.Invoke(_originalHex);
        ResultHex = _originalHex;
        _resultSet = true;
        DialogResult = false;
    }

    private void OnDefault(object sender, RoutedEventArgs e)
    {
        ApplyHex(_defaultHex, live: true);
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_dropperActive)
            {
                StopDropper();
                e.Handled = true;
                return;
            }

            OnCancel(sender, e);
            e.Handled = true;
        }
    }

    // ------------------------------------------------------------------
    // Пипетка: одиночный захват пикселя в памяти, без сохранения
    // скриншотов и без сетевых обращений. Активируется только кнопкой,
    // ESC отменяет.
    // ------------------------------------------------------------------

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private const int VK_ESCAPE = 0x1B;
    private const int VK_LBUTTON = 0x01;

    private void OnEyedropper(object sender, RoutedEventArgs e)
    {
        _dropperActive = true;
        Opacity = 0.05; // почти невидимо, окно остаётся живым для ESC
        HintText.Text =
            "Пипетка: нажмите ЛКМ на нужный пиксель. ESC — отмена.";
        _dropperTimer.Start();
    }

    private void PollDropper()
    {
        if (!_dropperActive) return;

        if ((GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0)
        {
            StopDropper();
            return;
        }

        if ((GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0)
        {
            try
            {
                if (!Native.GetCursorPos(out var point)) return;

                using var bitmap = new System.Drawing.Bitmap(1, 1);
                using (var g = System.Drawing.Graphics.FromImage(bitmap))
                {
                    g.CopyFromScreen(point.X, point.Y, 0, 0,
                        new System.Drawing.Size(1, 1));
                }

                var pixel = bitmap.GetPixel(0, 0);
                StopDropper();
                SetRgba(pixel.R, pixel.G, pixel.B, 255,
                    updateRgbFromHsv: true, live: true);
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn("ColorPicker",
                    "Пипетка: " + ex.Message);
                StopDropper();
            }
        }
    }

    private void StopDropper()
    {
        _dropperActive = false;
        _dropperTimer.Stop();
        Opacity = 1.0;
        HintText.Text =
            "Живой предпросмотр применяется сразу; «Отмена» возвращает " +
            "прежний цвет. Пипетка: нажмите и выберите точку на экране, " +
            "ESC — отмена.";
    }

    // ------------------------------------------------------------------
    // Утилиты
    // ------------------------------------------------------------------

    private static double Clamp(double v, double min, double max) =>
        v < min ? min : v > max ? max : v;

    public static void RgbToHsv(byte r, byte g, byte b,
        out double h, out double s, out double v)
    {
        double rr = r / 255.0, gg = g / 255.0, bb = b / 255.0;
        double max = Math.Max(rr, Math.Max(gg, bb));
        double min = Math.Min(rr, Math.Min(gg, bb));
        double delta = max - min;

        v = max;
        s = max <= 0 ? 0 : delta / max;

        if (delta <= 0)
        {
            h = 0;
        }
        else if (Math.Abs(max - rr) < 1e-9)
        {
            h = 60 * (((gg - bb) / delta) % 6);
        }
        else if (Math.Abs(max - gg) < 1e-9)
        {
            h = 60 * ((bb - rr) / delta + 2);
        }
        else
        {
            h = 60 * ((rr - gg) / delta + 4);
        }

        if (h < 0) h += 360;
    }

    public static void HsvToRgb(double h, double s, double v,
        out byte r, out byte g, out byte b)
    {
        h = ((h % 360) + 360) % 360;
        double c = v * s;
        double x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        double m = v - c;

        double rr, gg, bb;
        if (h < 60) { rr = c; gg = x; bb = 0; }
        else if (h < 120) { rr = x; gg = c; bb = 0; }
        else if (h < 180) { rr = 0; gg = c; bb = x; }
        else if (h < 240) { rr = 0; gg = x; bb = c; }
        else if (h < 300) { rr = x; gg = 0; bb = c; }
        else { rr = c; gg = 0; bb = x; }

        r = (byte)Math.Round((rr + m) * 255);
        g = (byte)Math.Round((gg + m) * 255);
        b = (byte)Math.Round((bb + m) * 255);
    }
}
