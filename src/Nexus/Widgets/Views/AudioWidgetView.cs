using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NexusDesktop.Models;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Widgets;

public class AudioWidgetViewModel : WidgetViewModelBase
{
    public AudioWidgetViewModel(WidgetInstance instance) : base(instance) { }

    public string DeviceAName => App.Audio?.DeviceA?.Name ?? "Устройство A";
    public string DeviceBName => App.Audio?.DeviceB?.Name ?? "Устройство B";
    public bool IsAActive => App.Audio?.DefaultDevice?.Id == App.Audio?.DeviceAId;
    public bool IsBActive => App.Audio?.DefaultDevice?.Id == App.Audio?.DeviceBId;
    public double Volume
    {
        get => (App.Audio?.Volume ?? 1f) * 100;
        set => App.Audio?.SetVolume((float)(value / 100.0));
    }

    public bool IsMuted => App.Audio?.IsMuted ?? false;
    public string VolumeText => IsMuted
        ? "Без звука"
        : $"{Math.Round(Volume)}%";

    public void Attach()
    {
        if (App.Audio is null) return;
        App.Audio.DevicesChanged -= OnChanged;
        App.Audio.DevicesChanged += OnChanged;
        App.Audio.DefaultDeviceChanged -= OnDefaultChanged;
        App.Audio.DefaultDeviceChanged += OnDefaultChanged;
        App.Audio.VolumeChanged -= OnVolumeChanged;
        App.Audio.VolumeChanged += OnVolumeChanged;
        Refresh();
    }

    public void Detach()
    {
        if (App.Audio is null) return;
        App.Audio.DevicesChanged -= OnChanged;
        App.Audio.DefaultDeviceChanged -= OnDefaultChanged;
        App.Audio.VolumeChanged -= OnVolumeChanged;
    }

    private void OnChanged() => Refresh();
    private void OnDefaultChanged(AudioDeviceModel? _) => Refresh();
    private void OnVolumeChanged() => Refresh();

    public void Refresh()
    {
        OnPropertyChanged(nameof(DeviceAName));
        OnPropertyChanged(nameof(DeviceBName));
        OnPropertyChanged(nameof(IsAActive));
        OnPropertyChanged(nameof(IsBActive));
        OnPropertyChanged(nameof(Volume));
        OnPropertyChanged(nameof(IsMuted));
        OnPropertyChanged(nameof(VolumeText));
    }

    public void SwitchToA() => App.Audio?.SwitchABTo(true);
    public void SwitchToB() => App.Audio?.SwitchABTo(false);
    public void ToggleMute() => App.Audio?.ToggleMute();
}

public sealed class AudioWidgetView : UserControl
{
    private readonly AudioWidgetViewModel _vm;
    private readonly Button _btnA;
    private readonly Button _btnB;
    private readonly Slider _volume;
    private readonly TextBlock _volumeText;
    private readonly Button _muteButton;

    public AudioWidgetView(WidgetInstance instance)
    {
        _vm = new AudioWidgetViewModel(instance);
        DataContext = _vm;

        Background = Brushes.Transparent;
        Padding = new Thickness(12);

        _btnA = DeviceButton(() => _vm.DeviceAName, () => _vm.IsAActive,
            _vm.SwitchToA);
        _btnB = DeviceButton(() => _vm.DeviceBName, () => _vm.IsBActive,
            _vm.SwitchToB);

        var devices = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        devices.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        devices.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        devices.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_btnA, 0);
        Grid.SetColumn(_btnB, 2);
        devices.Children.Add(_btnA);
        devices.Children.Add(_btnB);

        _volume = new Slider
        {
            Minimum = 0,
            Maximum = 100,
            Style = (Style)Application.Current.FindResource("Slider.Dark"),
            VerticalAlignment = VerticalAlignment.Center
        };
        _volume.ValueChanged += (_, e) =>
        {
            if (_volume.IsMouseCaptureWithin || _volume.IsMouseOver)
                _vm.Volume = e.NewValue;
        };

        _volumeText = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
            FontSize = 11,
            Foreground = new SolidColorBrush(_vm.TextColor) { Opacity = 0.75 },
            Width = 64,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };

        _muteButton = new Button
        {
            Content = "Звук",
            Width = 30,
            Height = 26,
            Margin = new Thickness(6, 0, 0, 0),
            FontSize = 12,
            Background = new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x3B)),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            Command = new RelayCommand(_vm.ToggleMute)
        };

        var volumeRow = new DockPanel();
        DockPanel.SetDock(_volumeText, Dock.Right);
        DockPanel.SetDock(_muteButton, Dock.Right);
        volumeRow.Children.Add(_volumeText);
        volumeRow.Children.Add(_muteButton);
        volumeRow.Children.Add(_volume);

        Content = new StackPanel
        {
            Children =
            {
                devices,
                new TextBlock
                {
                    Text = "ГРОМКОСТЬ",
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = _vm.AccentBrush,
                    Margin = new Thickness(2, 0, 0, 4)
                },
                volumeRow
            }
        };

        Loaded += (_, _) => _vm.Attach();
        Unloaded += (_, _) => _vm.Detach();
        _vm.PropertyChanged += (_, _) => SyncState();

        SyncState();
    }

    private void SyncState()
    {
        _btnA.Content = Block(_vm.DeviceAName, _vm.IsAActive);
        _btnB.Content = Block(_vm.DeviceBName, _vm.IsBActive);
        _volumeText.Text = _vm.VolumeText;
        _muteButton.Content = _vm.IsMuted ? "Включить" : "Отключить";

        if (!_volume.IsMouseCaptureWithin)
            _volume.Value = _vm.Volume;
    }

    private static UIElement Block(string name, bool active) =>
        new StackPanel
        {
            Orientation = Orientation.Vertical,
            Children =
            {
                new TextBlock
                {
                    Text = name,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = active ? Brushes.White : new SolidColorBrush(
                        Color.FromRgb(0xA5, 0xA5, 0xB0)),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextAlignment = TextAlignment.Center,
                    MaxWidth = 110
                },
                new TextBlock
                {
                    Text = active ? "активно" : "нажмите",
                    FontSize = 9,
                    Foreground = active
                        ? new SolidColorBrush(Color.FromRgb(0xFF, 0x40, 0x33))
                        : new SolidColorBrush(Color.FromRgb(0x70, 0x70, 0x78)),
                    TextAlignment = TextAlignment.Center
                }
            }
        };

    private static Button DeviceButton(Func<string> name, Func<bool> active,
        Action switchTo)
    {
        var button = new Button
        {
            Height = 46,
            Margin = new Thickness(0, 0, 6, 0),
            Padding = new Thickness(6),
            Background = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x2C)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            Command = new RelayCommand(switchTo)
        };
        return button;
    }
}
