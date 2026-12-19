using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusDesktop.Models;
using NexusDesktop.Services;

namespace NexusDesktop.ViewModels;

public class DashboardViewModel : ViewModelBase
{
    private ImageSource? _cover;
    private string _title = "Ничего не играет";
    private string _artist = "Запустите музыкальный плеер";
    private string _source = "";
    private bool _isPlaying;
    private bool _canPrev;
    private bool _canNext;
    private bool _canToggle;
    private bool _showProgress;
    private double _progress;

    private string _defaultDevice = "—";
    private string _deviceA = "Устройство A";
    private string _deviceB = "Устройство B";
    private bool _isAActive;
    private bool _isBActive;
    private double _volume = 100;
    private bool _muted;

    private int _widgetCount;
    private string _themeName = "Crimson";
    private bool _editMode;
    private bool _miniPlayerEnabled = true;

    public DashboardViewModel()
    {
        PlayPause = new AsyncRelayCommand(() =>
            App.Media?.TogglePlayPauseAsync() ?? System.Threading.Tasks.Task.CompletedTask);
        Next = new AsyncRelayCommand(() =>
            App.Media?.NextAsync() ?? System.Threading.Tasks.Task.CompletedTask);
        Previous = new AsyncRelayCommand(() =>
            App.Media?.PreviousAsync() ?? System.Threading.Tasks.Task.CompletedTask);

        SwitchA = new RelayCommand(() => App.Audio?.SwitchABTo(true));
        SwitchB = new RelayCommand(() => App.Audio?.SwitchABTo(false));
        ToggleMute = new RelayCommand(() => App.Audio?.ToggleMute());

        AddWidget = new RelayCommand(() => App.Navigate("widgets"));
        ToggleEdit = new RelayCommand(() => App.Widgets?.ToggleEditMode());
        OpenMiniPlayerSettings = new RelayCommand(() => App.Navigate("taskbar"));
    }

    public string Heading => "Панель управления";
    public string Subheading => "Твой рабочий стол. Твои правила.";
    public string Version => $"NEXUS Desktop {App.VersionText}";

    // Media ------------------------------------------------------------
    public ImageSource? Cover => _cover;
    public string TrackTitle => _title;
    public string TrackArtist => _artist;
    public string TrackSource => _source;
    public bool IsPlaying => _isPlaying;
    public bool CanPrev => _canPrev;
    public bool CanNext => _canNext;
    public bool CanToggle => _canToggle;
    public bool ShowProgress => _showProgress;
    public double Progress => _progress;

    public AsyncRelayCommand PlayPause { get; }
    public AsyncRelayCommand Next { get; }
    public AsyncRelayCommand Previous { get; }

    // Audio ------------------------------------------------------------
    public string DefaultDeviceName => _defaultDevice;
    public string DeviceAName => _deviceA;
    public string DeviceBName => _deviceB;
    public bool IsAActive => _isAActive;
    public bool IsBActive => _isBActive;
    public double Volume
    {
        get => _volume;
        set
        {
            if (SetProperty(ref _volume, value))
                App.Audio?.SetVolume((float)(value / 100.0));
        }
    }

    public bool IsMuted => _muted;
    public RelayCommand SwitchA { get; }
    public RelayCommand SwitchB { get; }
    public RelayCommand ToggleMute { get; }

    // Desktop ----------------------------------------------------------
    public int WidgetCount => _widgetCount;
    public string ThemeName => _themeName;
    public bool EditMode
    {
        get => _editMode;
        set
        {
            if (_editMode == value) return;
            App.Widgets?.SetEditMode(value);
            OnPropertyChanged();
        }
    }

    public bool MiniPlayerEnabled
    {
        get => _miniPlayerEnabled;
        set
        {
            if (!SetProperty(ref _miniPlayerEnabled, value)) return;
            App.Settings.Current.MiniPlayer.Enabled = value;
            App.Settings.Save();
            App.RefreshOverlay();
        }
    }

    public RelayCommand AddWidget { get; }
    public RelayCommand ToggleEdit { get; }
    public RelayCommand OpenMiniPlayerSettings { get; }

    // Refresh ----------------------------------------------------------

    public void Attach()
    {
        if (App.Media is not null)
        {
            App.Media.MediaChanged += OnMedia;
            OnMedia(App.Media.Current);
        }

        if (App.Audio is not null)
        {
            App.Audio.DevicesChanged += OnAudio;
            App.Audio.DefaultDeviceChanged += OnDefaultDevice;
            App.Audio.VolumeChanged += OnAudio;
            OnAudio();
        }

        if (App.Widgets is not null)
        {
            App.Widgets.WidgetsChanged += OnWidgets;
            App.Widgets.EditModeChanged += OnWidgets;
            OnWidgets();
        }

        OnTheme();
        OnPropertyChanged(nameof(Version));
        MiniPlayerEnabled = App.Settings.Current.MiniPlayer.Enabled;
    }

    public void Detach()
    {
        if (App.Media is not null) App.Media.MediaChanged -= OnMedia;
        if (App.Audio is not null)
        {
            App.Audio.DevicesChanged -= OnAudio;
            App.Audio.DefaultDeviceChanged -= OnDefaultDevice;
            App.Audio.VolumeChanged -= OnAudio;
        }

        if (App.Widgets is not null)
        {
            App.Widgets.WidgetsChanged -= OnWidgets;
            App.Widgets.EditModeChanged -= OnWidgets;
        }
    }

    private void OnTheme()
    {
        _themeName = App.Settings.Current.Theme.Name;
        OnPropertyChanged(nameof(ThemeName));
    }

    private async System.Threading.Tasks.Task LoadCoverAsync(string? path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) ||
                !System.IO.File.Exists(path))
            {
                _cover = null;
                OnPropertyChanged(nameof(Cover));
                return;
            }

            byte[] bytes = await System.IO.File.ReadAllBytesAsync(path);
            using var stream = new System.IO.MemoryStream(bytes);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            _cover = image;
            OnPropertyChanged(nameof(Cover));
        }
        catch
        {
            _cover = null;
            OnPropertyChanged(nameof(Cover));
        }
    }

    private void OnMedia(MediaSnapshot snapshot)
    {
        _title = snapshot.HasSession ? snapshot.Title : "Ничего не играет";
        _artist = snapshot.HasSession
            ? (string.IsNullOrWhiteSpace(snapshot.Artist)
                ? snapshot.AppName : snapshot.Artist)
            : "Запустите музыкальный плеер";
        _source = snapshot.AppName;
        _isPlaying = snapshot.IsPlaying;
        _canPrev = snapshot.CanGoPrevious;
        _canNext = snapshot.CanGoNext;
        _canToggle = snapshot.CanTogglePlayPause;
        _showProgress = snapshot.TimelineSupported &&
                        snapshot.Duration > TimeSpan.Zero;
        _progress = snapshot.Duration > TimeSpan.Zero
            ? snapshot.Position.TotalSeconds /
              snapshot.Duration.TotalSeconds * 100
            : 0;

        OnPropertyChanged(nameof(TrackTitle));
        OnPropertyChanged(nameof(TrackArtist));
        OnPropertyChanged(nameof(TrackSource));
        OnPropertyChanged(nameof(IsPlaying));
        OnPropertyChanged(nameof(CanPrev));
        OnPropertyChanged(nameof(CanNext));
        OnPropertyChanged(nameof(CanToggle));
        OnPropertyChanged(nameof(ShowProgress));
        OnPropertyChanged(nameof(Progress));

        _ = LoadCoverAsync(snapshot.CoverPath);
    }

    private void OnAudio()
    {
        var audio = App.Audio;
        _defaultDevice = audio?.DefaultDevice?.Name ?? "Устройство не найдено";
        _deviceA = audio?.DeviceA?.Name ?? "Устройство A не назначено";
        _deviceB = audio?.DeviceB?.Name ?? "Устройство B не назначено";
        _isAActive = audio?.DefaultDevice?.Id == audio?.DeviceAId &&
                     !string.IsNullOrEmpty(audio?.DeviceAId);
        _isBActive = audio?.DefaultDevice?.Id == audio?.DeviceBId &&
                     !string.IsNullOrEmpty(audio?.DeviceBId);
        _volume = (audio?.Volume ?? 1f) * 100;
        _muted = audio?.IsMuted ?? false;

        OnPropertyChanged(nameof(DefaultDeviceName));
        OnPropertyChanged(nameof(DeviceAName));
        OnPropertyChanged(nameof(DeviceBName));
        OnPropertyChanged(nameof(IsAActive));
        OnPropertyChanged(nameof(IsBActive));
        OnPropertyChanged(nameof(Volume));
        OnPropertyChanged(nameof(IsMuted));
    }

    private void OnDefaultDevice(AudioDeviceModel? _) => OnAudio();

    private void OnWidgets()
    {
        _widgetCount = App.Widgets?.ActiveCount ?? 0;
        _editMode = App.Widgets?.EditMode ?? false;
        _themeName = App.Settings.Current.Theme.Name;

        OnPropertyChanged(nameof(WidgetCount));
        OnPropertyChanged(nameof(EditMode));
        OnPropertyChanged(nameof(ThemeName));
    }
}
