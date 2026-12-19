using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using NexusDesktop.Models;

namespace NexusDesktop.Widgets;

public class ClockWidgetViewModel : WidgetViewModelBase
{
    public ClockWidgetViewModel(WidgetInstance instance) : base(instance) { }

    public bool ShowSeconds => Opt("showSeconds", false);
    public bool Format24 => Opt("format24", true);
    public bool ShowDate => Opt("showDate", true);
    public bool AccentLine => Opt("accentLine", true);

    public void UpdateAll() => NotifyOptionsChanged();
}

public sealed class ClockWidgetView : UserControl
{
    private readonly ClockWidgetViewModel _vm;
    private readonly TextBlock _time;
    private readonly TextBlock _date;
    private readonly Border _accent;
    private readonly DispatcherTimer _timer;

    public ClockWidgetView(WidgetInstance instance)
    {
        _vm = new ClockWidgetViewModel(instance);
        DataContext = _vm;

        Background = Brushes.Transparent;

        _accent = new Border
        {
            Width = 4,
            Background = _vm.AccentBrush,
            CornerRadius = new CornerRadius(2),
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = new Thickness(0, 4, 0, 4),
            Visibility = _vm.AccentLine ? Visibility.Visible : Visibility.Collapsed
        };

        _time = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
            FontWeight = FontWeights.Bold,
            Foreground = _vm.TextBrush,
            FontSize = Math.Max(18, instance.FontSize * 2.4),
            VerticalAlignment = VerticalAlignment.Bottom
        };

        _date = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
            Foreground = new SolidColorBrush(_vm.TextColor) { Opacity = 0.72 },
            FontSize = Math.Max(10, instance.FontSize * 0.92),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 0, 0)
        };

        var text = new StackPanel { Margin = new Thickness(14, 8, 10, 8) };
        text.Children.Add(_time);
        text.Children.Add(_date);

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        Grid.SetColumn(_accent, 0);
        Grid.SetColumn(text, 1);
        root.Children.Add(_accent);
        root.Children.Add(text);

        Content = root;

        _vm.OptionsChanged += Refresh;
        Refresh();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += (_, _) => UpdateClock();
        _timer.Start();

        Unloaded += (_, _) => _timer.Stop();
    }

    private void Refresh()
    {
        _accent.Visibility = _vm.AccentLine
            ? Visibility.Visible : Visibility.Collapsed;
        _accent.Background = _vm.AccentBrush;
        _time.Foreground = _vm.TextBrush;
        _time.FontSize = Math.Max(18, _vm.FontSize * 2.4);
        _date.FontSize = Math.Max(10, _vm.FontSize * 0.92);
        _date.Visibility = _vm.ShowDate ? Visibility.Visible : Visibility.Collapsed;
        UpdateClock();
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;

        _time.Text = now.ToString(_vm.Format24 ? "HH:mm" : "h:mm tt");

        if (_vm.ShowSeconds)
            _time.Text += now.ToString(_vm.Format24 ? ":ss" : ":ss tt");

        if (_vm.ShowDate)
        {
            _date.Text = now.ToString("dddd, d MMMM",
                System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));
        }
    }
}
