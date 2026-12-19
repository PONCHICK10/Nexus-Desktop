using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NexusDesktop.Models;
using NexusDesktop.ViewModels;

using NexusDesktop.Services;

namespace NexusDesktop.Widgets;

public class NetworkWidgetViewModel : WidgetViewModelBase
{
    public NetworkWidgetViewModel(WidgetInstance instance) : base(instance) { }

    public string DownText =>
        NetworkMonitorService.FormatSpeed(App.NetworkMonitor?.DownBps ?? 0);
    public string UpText =>
        NetworkMonitorService.FormatSpeed(App.NetworkMonitor?.UpBps ?? 0);
    public string Adapter =>
        App.NetworkMonitor?.AdapterName ?? "Сеть";

    public string AdapterFilter => Opt("adapter", "");

    public void Attach()
    {
        if (App.NetworkMonitor is null) return;
        App.NetworkMonitor.Configure(AdapterFilter);
        App.NetworkMonitor.Attach();
        App.NetworkMonitor.Updated -= OnUpdated;
        App.NetworkMonitor.Updated += OnUpdated;
        OnUpdated();
    }

    public void Detach()
    {
        if (App.NetworkMonitor is null) return;
        App.NetworkMonitor.Updated -= OnUpdated;
        App.NetworkMonitor.Detach();
    }

    private void OnUpdated()
    {
        OnPropertyChanged(nameof(DownText));
        OnPropertyChanged(nameof(UpText));
        OnPropertyChanged(nameof(Adapter));
    }

    public void RefreshOptions()
    {
        App.NetworkMonitor?.Configure(AdapterFilter);
        NotifyOptionsChanged();
        OnUpdated();
    }
}

public sealed class NetworkWidgetView : UserControl
{
    private readonly NetworkWidgetViewModel _vm;
    private readonly TextBlock _down;
    private readonly TextBlock _up;
    private readonly TextBlock _adapter;

    public NetworkWidgetView(WidgetInstance instance)
    {
        _vm = new NetworkWidgetViewModel(instance);
        DataContext = _vm;

        Background = Brushes.Transparent;
        Padding = new Thickness(12);

        var accent = _vm.AccentBrush;

        _adapter = new TextBlock
        {
            Text = _vm.Adapter,
            FontSize = 9.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = accent,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(2, 0, 0, 6)
        };

        _down = Stat("▼", _vm.DownText, _vm.TextBrush);
        _up = Stat("▲", _vm.UpText, _vm.TextBrush);

        var stats = new Grid { Margin = new Thickness(2, 0, 2, 0) };
        stats.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        stats.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var downPanel = (StackPanel)_down.Parent;
        var upPanel = (StackPanel)_up.Parent;
        Grid.SetColumn(downPanel, 0);
        Grid.SetColumn(upPanel, 1);
        stats.Children.Add(downPanel);
        stats.Children.Add(upPanel);

        var root = new StackPanel();
        root.Children.Add(_adapter);
        root.Children.Add(stats);
        Content = root;

        Loaded += (_, _) => _vm.Attach();
        Unloaded += (_, _) => _vm.Detach();

        _vm.PropertyChanged += (_, _) => Sync();
        Sync();
    }

    private void Sync()
    {
        _adapter.Text = _vm.Adapter;
        _down.Text = _vm.DownText;
        _up.Text = _vm.UpText;
    }

    private static TextBlock Stat(string glyph, string value, Brush brush)
    {
        var text = new TextBlock
        {
            Text = value,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = brush
        };

        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 4)
        };
        panel.Children.Add(new TextBlock
        {
            Text = glyph,
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x40, 0x33)),
            Margin = new Thickness(0, 0, 5, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        panel.Children.Add(text);

        // Keep a reference to the value block via Tag for updates.
        text.Tag = panel;
        return text;
    }
}
