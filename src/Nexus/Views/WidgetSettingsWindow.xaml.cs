using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using NexusDesktop.Models;
using NexusDesktop.Widgets;

namespace NexusDesktop.Views;

public partial class WidgetSettingsWindow : Window
{
    private readonly WidgetInstance _instance;

    public WidgetSettingsWindow(WidgetInstance instance)
    {
        InitializeComponent();
        _instance = instance;

        HeaderText.Text = $"Настройки: {instance.Name}";
        Title = $"Настройки — {instance.Name}";

        // Common fields
        NameBox.Text = instance.Name;
        XBox.Text = instance.X.ToString("0.#", CultureInfo.InvariantCulture);
        YBox.Text = instance.Y.ToString("0.#", CultureInfo.InvariantCulture);
        WidthBox.Text = instance.Width.ToString("0.#", CultureInfo.InvariantCulture);
        HeightBox.Text = instance.Height.ToString("0.#", CultureInfo.InvariantCulture);
        ScaleBox.Text = instance.Scale.ToString("0.##", CultureInfo.InvariantCulture);
        FontSizeBox.Text = instance.FontSize.ToString("0.#", CultureInfo.InvariantCulture);
        BgBox.Text = instance.BackgroundColor;
        TextBox_.Text = instance.TextColor;
        AccentBox.Text = instance.AccentColor;
        OpacityBox.Text = instance.BackgroundOpacity.ToString("0.##", CultureInfo.InvariantCulture);
        RadiusBox.Text = instance.CornerRadius.ToString("0.#", CultureInfo.InvariantCulture);

        ShadowToggle.IsChecked = instance.Shadow;
        BorderToggle.IsChecked = instance.Border;
        TransparentToggle.IsChecked = instance.TransparentBackground;
        LockedToggle.IsChecked = instance.Locked;
        ClickThroughToggle.IsChecked = instance.ClickThrough;
        TopmostToggle.IsChecked = instance.Topmost;

        // Type specific
        bool isClock = instance.Type == WidgetTypes.Clock;
        bool isSystem = instance.Type == WidgetTypes.System;
        bool isQuick = instance.Type == WidgetTypes.QuickLaunch;
        bool isNetwork = instance.Type == WidgetTypes.Network;

        ClockOptions.Visibility = isClock ? Visibility.Visible : Visibility.Collapsed;
        SystemOptions.Visibility = isSystem ? Visibility.Visible : Visibility.Collapsed;
        QuickLaunchOptions.Visibility = isQuick ? Visibility.Visible : Visibility.Collapsed;
        NetworkOptions.Visibility = isNetwork ? Visibility.Visible : Visibility.Collapsed;
        TypeHeader.Visibility =
            isClock || isSystem || isQuick || isNetwork
                ? Visibility.Visible : Visibility.Collapsed;

        if (isClock)
        {
            ClockSeconds.IsChecked = instance.Options.Get("showSeconds", false);
            Clock24.IsChecked = instance.Options.Get("format24", true);
            ClockDate.IsChecked = instance.Options.Get("showDate", true);
            ClockAccent.IsChecked = instance.Options.Get("accentLine", true);
        }

        if (isSystem)
        {
            SystemCpu.IsChecked = instance.Options.Get("showCpu", true);
            SystemRam.IsChecked = instance.Options.Get("showRam", true);
        }

        if (isQuick)
            ColumnsBox.Text = instance.Options.Get("columns", 4).ToString();

        if (isNetwork)
            AdapterBox.Text = instance.Options.Get("adapter", "");
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void OnCloseClicked(object sender, RoutedEventArgs e) => Close();

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var i = _instance;

        i.Name = string.IsNullOrWhiteSpace(NameBox.Text)
            ? i.Name : NameBox.Text.Trim();

        i.X = Parse(XBox.Text, i.X);
        i.Y = Parse(YBox.Text, i.Y);
        i.Width = Math.Clamp(Parse(WidthBox.Text, i.Width), 80, 1600);
        i.Height = Math.Clamp(Parse(HeightBox.Text, i.Height), 60, 1200);
        i.Scale = Math.Clamp(Parse(ScaleBox.Text, i.Scale), 0.25, 4);
        i.FontSize = Math.Clamp(Parse(FontSizeBox.Text, i.FontSize), 6, 72);

        if (IsValidColor(BgBox.Text)) i.BackgroundColor = BgBox.Text.Trim();
        if (IsValidColor(TextBox_.Text)) i.TextColor = TextBox_.Text.Trim();
        if (IsValidColor(AccentBox.Text)) i.AccentColor = AccentBox.Text.Trim();

        i.BackgroundOpacity = Math.Clamp(
            Parse(OpacityBox.Text, i.BackgroundOpacity), 0, 1);
        i.CornerRadius = Math.Clamp(
            Parse(RadiusBox.Text, i.CornerRadius), 0, 48);

        i.Shadow = ShadowToggle.IsChecked == true;
        i.Border = BorderToggle.IsChecked == true;
        i.TransparentBackground = TransparentToggle.IsChecked == true;
        i.Locked = LockedToggle.IsChecked == true;
        i.ClickThrough = ClickThroughToggle.IsChecked == true;
        i.Topmost = TopmostToggle.IsChecked == true;

        if (i.Type == WidgetTypes.Clock)
        {
            i.Options.Set("showSeconds", ClockSeconds.IsChecked == true);
            i.Options.Set("format24", Clock24.IsChecked == true);
            i.Options.Set("showDate", ClockDate.IsChecked == true);
            i.Options.Set("accentLine", ClockAccent.IsChecked == true);
        }

        if (i.Type == WidgetTypes.System)
        {
            i.Options.Set("showCpu", SystemCpu.IsChecked == true);
            i.Options.Set("showRam", SystemRam.IsChecked == true);
        }

        if (i.Type == WidgetTypes.QuickLaunch &&
            int.TryParse(ColumnsBox.Text, out int columns))
        {
            i.Options.Set("columns", Math.Clamp(columns, 1, 8));
        }

        if (i.Type == WidgetTypes.Network)
        {
            i.Options.Set("adapter", AdapterBox.Text.Trim());
            App.NetworkMonitor?.EnsureStarted(
                i.Options.Get("adapter", ""));
        }

        App.Settings.Save();
        App.Widgets?.RefreshWindow(i);

        DialogResult = true;
        Close();
    }

    private static double Parse(string text, double fallback) =>
        double.TryParse(text, NumberStyles.Float,
            CultureInfo.InvariantCulture, out var value)
            ? value
            : fallback;

    private static bool IsValidColor(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        try
        {
            _ = (System.Windows.Media.Color)System.Windows.Media
                .ColorConverter.ConvertFromString(text.Trim());
            return true;
        }
        catch
        {
            return false;
        }
    }
}
