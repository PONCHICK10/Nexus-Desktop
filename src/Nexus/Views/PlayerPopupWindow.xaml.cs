using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NexusDesktop.Interop;
using NexusDesktop.Models;
using NexusDesktop.Services;

namespace NexusDesktop.Views;

/// <summary>
/// Expanded player opened from the mini-player: album art, seek,
/// transport, volume and output device selection.
/// </summary>
public partial class PlayerPopupWindow : Window
{
    private readonly TaskbarOverlayWindow _owner;
    private readonly DispatcherTimer _tick;
    private MediaSnapshot _snapshot = MediaSnapshot.Empty;
    private string? _coverPath;
    private bool _syncingVolume;
    private bool _syncingProgress;
    private bool _syncingDevice;

    public PlayerPopupWindow(TaskbarOverlayWindow owner)
    {
        InitializeComponent();

        _owner = owner;

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            Native.AddExStyle(hwnd, Native.WS_EX_TOOLWINDOW);

            // Subtle system acrylic when the theme allows blur.
            if (App.Settings.Current.Theme.Blur)
                BlurService.TryEnableAcrylic(hwnd, "#E6141419");
        };

        Loaded += (_, _) =>
        {
            PositionAboveTaskbar();

            Opacity = 0;
            var show = new DoubleAnimation
            {
                From = 0,
                To = 1,
                Duration = TimeSpan.FromMilliseconds(160)
            };
            BeginAnimation(OpacityProperty, show);

            Deactivated += (_, _) => Close();

            if (App.Media is not null)
            {
                App.Media.MediaChanged += OnMedia;
                ApplySnapshot(App.Media.Current);
            }

            if (App.Audio is not null)
            {
                App.Audio.VolumeChanged += OnVolume;
                App.Audio.DevicesChanged += OnDevices;
                RefreshDevices();
                RefreshVolume();
            }

            _tick.Start();
            Focus();
        };

        Closed += (_, _) =>
        {
            _tick.Stop();

            if (App.Media is not null)
                App.Media.MediaChanged -= OnMedia;

            if (App.Audio is not null)
            {
                App.Audio.VolumeChanged -= OnVolume;
                App.Audio.DevicesChanged -= OnDevices;
            }
        };

        _tick = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(700)
        };
        _tick.Tick += (_, _) =>
        {
            if (App.Media is not null)
                ApplySnapshot(App.Media.Current);
        };

    }

    private void PositionAboveTaskbar()
    {
        var anchor = _owner.GetAnchor();
        Left = anchor.X;
        Top = anchor.Y - Height - 4;

        var info = TaskbarService.GetInfo();
        if (!info.IsEmpty)
        {
            double dpi = TaskbarService.GetScaleForHwnd(
                TaskbarService.FindTaskbar());
            double width = Width;

            double x = anchor.X;
            if (x + width > info.Right / dpi - 8)
                x = info.Right / dpi - width - 8;
            if (x < info.Left / dpi)
                x = info.Left / dpi;

            Left = x;
            Top = anchor.Y - Height - 4;
        }
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    // ------------------------------------------------------------------
    // Media
    // ------------------------------------------------------------------

    private void OnMedia(MediaSnapshot snapshot) =>
        Dispatcher.BeginInvoke(() => ApplySnapshot(snapshot));

    private void ApplySnapshot(MediaSnapshot snapshot)
    {
        _snapshot = snapshot;

        TitleText.Text = snapshot.HasSession
            ? snapshot.Title : "Ничего не играет";
        ArtistText.Text = snapshot.Artist;
        SourceText.Text = snapshot.AppName;

        PrevButton.IsEnabled = snapshot.CanGoPrevious;
        NextButton.IsEnabled = snapshot.CanGoNext;
        PlayButton.IsEnabled = snapshot.CanTogglePlayPause;
        PlayButton.Content = snapshot.IsPlaying ? "❚❚" : "▶";

        _syncingProgress = true;
        try
        {
            if (snapshot.TimelineSupported &&
                snapshot.Duration > TimeSpan.Zero)
            {
                ProgressSlider.IsEnabled = snapshot.CanSeek;
                ProgressSlider.Value =
                    snapshot.Position.TotalSeconds /
                    snapshot.Duration.TotalSeconds * 100;
                PositionText.Text = MediaNames.FormatTime(snapshot.Position);
                DurationText.Text = MediaNames.FormatTime(snapshot.Duration);
            }
            else
            {
                ProgressSlider.IsEnabled = false;
                PositionText.Text = "0:00";
                DurationText.Text = "0:00";
            }
        }
        finally
        {
            _syncingProgress = false;
        }

        _ = LoadCoverAsync(snapshot.CoverPath);
    }

    private async System.Threading.Tasks.Task LoadCoverAsync(string? path)
    {
        if (path == _coverPath) return;
        _coverPath = path;

        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                CoverImage.Visibility = Visibility.Collapsed;
                CoverFallback.Visibility = Visibility.Visible;
                return;
            }

            byte[] bytes = await File.ReadAllBytesAsync(path);
            using var stream = new MemoryStream(bytes);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();

            if (path != _coverPath) return;

            CoverImage.Source = image;
            CoverImage.Visibility = Visibility.Visible;
            CoverFallback.Visibility = Visibility.Collapsed;
        }
        catch
        {
            CoverImage.Visibility = Visibility.Collapsed;
            CoverFallback.Visibility = Visibility.Visible;
        }
    }

    private async void OnPlayPause(object sender, RoutedEventArgs e)
    {
        if (App.Media is not null)
            await App.Media.TogglePlayPauseAsync();
    }

    private async void OnPrevious(object sender, RoutedEventArgs e)
    {
        if (App.Media is not null)
            await App.Media.PreviousAsync();
    }

    private async void OnNext(object sender, RoutedEventArgs e)
    {
        if (App.Media is not null)
            await App.Media.NextAsync();
    }

    private void OnProgressChanged(object sender,
        RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncingProgress || App.Media is null) return;
        if (_snapshot.Duration <= TimeSpan.Zero) return;

        var target = TimeSpan.FromSeconds(
            _snapshot.Duration.TotalSeconds * e.NewValue / 100.0);
        _ = App.Media.SeekAsync(target);
    }

    // ------------------------------------------------------------------
    // Volume / device
    // ------------------------------------------------------------------

    private void OnVolume() => Dispatcher.BeginInvoke(RefreshVolume);

    private void RefreshVolume()
    {
        _syncingVolume = true;
        try
        {
            VolumeSlider.Value = (App.Audio?.Volume ?? 1f) * 100;
        }
        finally
        {
            _syncingVolume = false;
        }
    }

    private void OnVolumeChanged(object sender,
        RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncingVolume) return;
        App.Audio?.SetVolume((float)(e.NewValue / 100.0));
    }

    private void OnDevices() => Dispatcher.BeginInvoke(RefreshDevices);

    private void RefreshDevices()
    {
        if (App.Audio is null) return;

        _syncingDevice = true;
        try
        {
            DeviceCombo.ItemsSource = null;
            DeviceCombo.ItemsSource = App.Audio.Devices;
            DeviceCombo.SelectedItem = App.Audio.DefaultDevice;
        }
        finally
        {
            _syncingDevice = false;
        }
    }

    private void OnDeviceChanged(object sender,
        SelectionChangedEventArgs e)
    {
        if (_syncingDevice) return;
        if (DeviceCombo.SelectedItem is AudioDeviceModel device)
            App.Audio?.SwitchToDevice(device.Id);
    }

    private void OnCloseClicked(object sender, RoutedEventArgs e) =>
        Close();
}
