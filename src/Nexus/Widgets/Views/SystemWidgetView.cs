using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NexusDesktop.Models;
using NexusDesktop.Services;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Widgets;

/// <summary>
/// VM виджета «Система»: читает снимки из SystemMonitorService.
/// Обновления приходят в UI-потоке (сервис сам маршализует), поэтому
/// обработчик безопасен для прямой записи в элементы управления.
/// </summary>
public sealed class SystemWidgetViewModel : WidgetViewModelBase
{
    private SystemStatsSnapshot _stats = SystemStatsSnapshot.LoadingSnapshot;

    public SystemWidgetViewModel(WidgetInstance instance) : base(instance) { }

    public SystemStatsSnapshot Stats => _stats;

    public bool Loading => _stats.Loading;

    public double Cpu => _stats.Loading ? 0 : _stats.CpuPercent;
    public string CpuText => _stats.Loading ? "…" : $"{_stats.CpuPercent:0}%";

    public double RamPercent => _stats.Loading ? 0 : _stats.RamPercent;
    public string RamText
    {
        get
        {
            if (_stats.Loading) return "…";
            double usedGb = _stats.UsedRam / (1024.0 * 1024 * 1024);
            double totalGb = _stats.TotalRam / (1024.0 * 1024 * 1024);
            return $"{usedGb:0.0} / {totalGb:0} ГБ";
        }
    }

    public double Gpu => _stats.GpuPercent ?? 0;
    public string GpuText => FormatMetric(
        _stats.GpuState, _stats.GpuPercent, "{0:0}%", "GPU");

    public double Temp => Math.Clamp(_stats.TemperatureC ?? 0, 0, 100);
    public string TempText => FormatMetric(
        _stats.TempState, _stats.TemperatureC, "{0:0}°C", "температура");

    /// <summary>Прозрачность строки при недоступном источнике.</summary>
    public double GpuOpacity => MetricOpacity(_stats.GpuState);
    public double TempOpacity => MetricOpacity(_stats.TempState);
    public double CpuOpacity => _stats.Loading ? 0.75 : 1;
    public double RamOpacity => _stats.Loading ? 0.75 : 1;

    public bool ShowCpu => Opt("showCpu", true);
    public bool ShowRam => Opt("showRam", true);
    public bool ShowGpu => Opt("showGpu", true);
    public bool ShowTemp => Opt("showTemp", true);

    private static string FormatMetric(MetricState state, double? value,
        string pattern, string sourceName)
    {
        return state switch
        {
            MetricState.Loading => "…",
            MetricState.Disabled => "выкл.",
            MetricState.Unavailable => "Недоступно",
            _ when value.HasValue => string.Format(pattern, value.Value),
            _ => $"Недоступно ({sourceName})"
        };
    }

    private static double MetricOpacity(MetricState state) => state switch
    {
        MetricState.Ok => 1.0,
        MetricState.Loading => 0.75,
        _ => 0.5
    };

    public void Attach()
    {
        if (App.SystemMonitor is null) return;
        App.SystemMonitor.Updated -= OnUpdated;
        App.SystemMonitor.Updated += OnUpdated;
        App.SystemMonitor.Attach();
        OnUpdated(App.SystemMonitor.Current);
    }

    public void Detach()
    {
        if (App.SystemMonitor is not null)
        {
            App.SystemMonitor.Updated -= OnUpdated;
            App.SystemMonitor.Detach();
        }
    }

    private void OnUpdated(SystemStatsSnapshot snapshot)
    {
        _stats = snapshot;
        OnPropertyChanged(nameof(Stats));
        OnPropertyChanged(nameof(Loading));
        OnPropertyChanged(nameof(Cpu));
        OnPropertyChanged(nameof(CpuText));
        OnPropertyChanged(nameof(RamPercent));
        OnPropertyChanged(nameof(RamText));
        OnPropertyChanged(nameof(Gpu));
        OnPropertyChanged(nameof(GpuText));
        OnPropertyChanged(nameof(Temp));
        OnPropertyChanged(nameof(TempText));
        OnPropertyChanged(nameof(GpuOpacity));
        OnPropertyChanged(nameof(TempOpacity));
        OnPropertyChanged(nameof(CpuOpacity));
        OnPropertyChanged(nameof(RamOpacity));
    }

    public void RefreshOptions() => NotifyOptionsChanged();
}

public sealed class SystemWidgetView : UserControl
{
    private readonly SystemWidgetViewModel _vm;
    private readonly ProgressBar _cpuBar;
    private readonly ProgressBar _ramBar;
    private readonly ProgressBar _gpuBar;
    private readonly ProgressBar _tempBar;
    private readonly TextBlock _cpuText;
    private readonly TextBlock _ramText;
    private readonly TextBlock _gpuText;
    private readonly TextBlock _tempText;
    private readonly StackPanel _cpuRow;
    private readonly StackPanel _ramRow;
    private readonly StackPanel _gpuRow;
    private readonly StackPanel _tempRow;

    public SystemWidgetView(WidgetInstance instance)
    {
        _vm = new SystemWidgetViewModel(instance);
        DataContext = _vm;

        Background = Brushes.Transparent;
        Padding = new Thickness(12);

        var accent = _vm.AccentBrush;
        var secondary = new SolidColorBrush(_vm.TextColor) { Opacity = 0.7 };

        _cpuText = RowValue(_vm.CpuText, _vm.TextBrush);
        _cpuBar = Bar(accent);
        _cpuRow = Row(RowLabel("ЦПУ", accent), _cpuText, _cpuBar);

        _ramText = RowValue(_vm.RamText, _vm.TextBrush);
        _ramBar = Bar(secondary);
        _ramRow = Row(RowLabel("ПАМЯТЬ", accent), _ramText, _ramBar);

        _gpuText = RowValue(_vm.GpuText, _vm.TextBrush);
        _gpuBar = Bar(accent);
        _gpuRow = Row(RowLabel("GPU", accent), _gpuText, _gpuBar);

        _tempText = RowValue(_vm.TempText, _vm.TextBrush);
        _tempBar = Bar(secondary);
        _tempRow = Row(RowLabel("ТЕМП.", accent), _tempText, _tempBar);

        var root = new StackPanel();
        root.Children.Add(new TextBlock
        {
            Text = "СИСТЕМА",
            FontSize = 9.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = accent,
            Margin = new Thickness(2, 0, 0, 4)
        });
        root.Children.Add(_cpuRow);
        root.Children.Add(_ramRow);
        root.Children.Add(_gpuRow);
        root.Children.Add(_tempRow);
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
        _gpuRow.Visibility = _vm.ShowGpu ? Visibility.Visible : Visibility.Collapsed;
        _tempRow.Visibility = _vm.ShowTemp ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Sync()
    {
        _cpuText.Text = _vm.CpuText;
        _ramText.Text = _vm.RamText;
        _gpuText.Text = _vm.GpuText;
        _tempText.Text = _vm.TempText;

        _cpuBar.Value = _vm.Cpu;
        _ramBar.Value = _vm.RamPercent;
        _gpuBar.Value = _vm.Gpu;
        _tempBar.Value = _vm.Temp;

        _cpuText.Opacity = _vm.CpuOpacity;
        _ramText.Opacity = _vm.RamOpacity;
        _gpuText.Opacity = _vm.GpuOpacity;
        _tempText.Opacity = _vm.TempOpacity;
        _cpuBar.Opacity = _vm.CpuOpacity;
        _ramBar.Opacity = _vm.RamOpacity;
        _gpuBar.Opacity = _vm.GpuOpacity;
        _tempBar.Opacity = _vm.TempOpacity;
    }

    private static TextBlock RowLabel(string text, Brush accent) => new()
    {
        Text = text,
        FontSize = 9.5,
        FontWeight = FontWeights.SemiBold,
        Foreground = accent,
        Width = 58,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static TextBlock RowValue(string text, Brush brush) => new()
    {
        Text = text,
        FontSize = 11,
        Foreground = brush,
        Width = 92,
        TextAlignment = TextAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static ProgressBar Bar(Brush fill) => new()
    {
        Height = 4,
        Maximum = 100,
        Margin = new Thickness(6, 0, 0, 0),
        Foreground = fill,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static StackPanel Row(TextBlock label, TextBlock value,
        ProgressBar bar)
    {
        var valueRow = new StackPanel { Margin = new Thickness(6, 2, 0, 5) };
        valueRow.Children.Add(new Grid
        {
            Children = { label, value }
        });
        valueRow.Children.Add(bar);
        return valueRow;
    }
}
