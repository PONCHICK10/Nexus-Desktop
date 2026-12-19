using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NexusDesktop.Models;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Widgets;

public class SystemWidgetViewModel : WidgetViewModelBase
{
    public SystemWidgetViewModel(WidgetInstance instance) : base(instance) { }

    public double Cpu => App.SystemMonitor?.CpuPercent ?? 0;
    public double RamPercent => App.SystemMonitor?.RamPercent ?? 0;
    public string CpuText => $"{Cpu:0}%";
    public string RamText
    {
        get
        {
            double usedGb = (App.SystemMonitor?.UsedRam ?? 0) /
                (1024.0 * 1024 * 1024);
            double totalGb = (App.SystemMonitor?.TotalRam ?? 0) /
                (1024.0 * 1024 * 1024);
            return $"{usedGb:0.0} / {totalGb:0} ГБ";
        }
    }

    public bool ShowRam => Opt("showRam", true);
    public bool ShowCpu => Opt("showCpu", true);

    public void Attach()
    {
        if (!App.GameModeActive)
            App.SystemMonitor?.EnsureStarted();
        if (App.SystemMonitor is null) return;
        App.SystemMonitor.Updated -= OnUpdated;
        App.SystemMonitor.Updated += OnUpdated;
        OnUpdated();
    }

    public void Detach()
    {
        if (App.SystemMonitor is not null)
            App.SystemMonitor.Updated -= OnUpdated;
    }

    private void OnUpdated()
    {
        OnPropertyChanged(nameof(Cpu));
        OnPropertyChanged(nameof(RamPercent));
        OnPropertyChanged(nameof(CpuText));
        OnPropertyChanged(nameof(RamText));
    }

    public void RefreshOptions() => NotifyOptionsChanged();
}

public sealed class SystemWidgetView : UserControl
{
    private readonly SystemWidgetViewModel _vm;
    private readonly ProgressBar _cpuBar;
    private readonly ProgressBar _ramBar;
    private readonly TextBlock _cpuText;
    private readonly TextBlock _ramText;
    private readonly TextBlock _cpuLabel;
    private readonly TextBlock _ramLabel;
    private readonly StackPanel _cpuRow;
    private readonly StackPanel _ramRow;

    public SystemWidgetView(WidgetInstance instance)
    {
        _vm = new SystemWidgetViewModel(instance);
        DataContext = _vm;

        Background = Brushes.Transparent;
        Padding = new Thickness(12);

        var accent = _vm.AccentBrush;
        var secondary = new SolidColorBrush(_vm.TextColor) { Opacity = 0.7 };

        _cpuLabel = RowLabel("ЦПУ", accent);
        _cpuText = RowValue(_vm.CpuText, _vm.TextBrush);
        _cpuBar = Bar(accent);

        _ramLabel = RowLabel("ПАМЯТЬ", accent);
        _ramText = RowValue(_vm.RamText, _vm.TextBrush);
        _ramBar = Bar(secondary);

        _cpuRow = Row(_cpuLabel, _cpuText, _cpuBar);
        _ramRow = Row(_ramLabel, _ramText, _ramBar);

        var root = new StackPanel();
        root.Children.Add(new TextBlock
        {
            Text = "СИСТЕМА",
            FontSize = 9.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = accent,
            Margin = new Thickness(2, 0, 0, 6)
        });
        root.Children.Add(_cpuRow);
        root.Children.Add(_ramRow);
        Content = root;

        Loaded += (_, _) => _vm.Attach();
        Unloaded += (_, _) => _vm.Detach();

        _vm.OptionsChanged += ApplyOptions;
        _vm.PropertyChanged += (_, _) => Sync();
        ApplyOptions();
        Sync();
    }

    private void ApplyOptions()
    {
        _cpuRow.Visibility = _vm.ShowCpu ? Visibility.Visible : Visibility.Collapsed;
        _ramRow.Visibility = _vm.ShowRam ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Sync()
    {
        _cpuText.Text = _vm.CpuText;
        _ramText.Text = _vm.RamText;
        _cpuBar.Value = _vm.Cpu;
        _ramBar.Value = _vm.RamPercent;
    }

    private static TextBlock RowLabel(string text, Brush accent) => new()
    {
        Text = text,
        FontSize = 10,
        FontWeight = FontWeights.SemiBold,
        Foreground = accent,
        Width = 64,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static TextBlock RowValue(string text, Brush brush) => new()
    {
        Text = text,
        FontSize = 11.5,
        Foreground = brush,
        Width = 96,
        TextAlignment = TextAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static ProgressBar Bar(Brush fill) => new()
    {
        Height = 5,
        Maximum = 100,
        Margin = new Thickness(8, 0, 0, 0),
        Foreground = fill,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static StackPanel Row(TextBlock label, TextBlock value,
        ProgressBar bar)
    {
        var valueRow = new StackPanel { Margin = new Thickness(8, 4, 0, 10) };
        valueRow.Children.Add(new Grid
        {
            Children = { label, value }
        });
        valueRow.Children.Add(bar);
        return valueRow;
    }
}
