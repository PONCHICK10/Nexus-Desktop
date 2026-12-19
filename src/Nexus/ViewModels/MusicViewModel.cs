using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusDesktop.Models;

namespace NexusDesktop.ViewModels;

public class MusicViewModel : ViewModelBase
{
    private ImageSource? _cover;
    private string _title = "Ничего не играет";
    private string _artist = "";
    private string _album = "";
    private string _source = "";
    private bool _isPlaying;
    private bool _showProgress;
    private double _progress;
    private string _positionText = "0:00";
    private string _durationText = "0:00";
    private double _volume = 100;
    private int _sourceMode;
    private MediaSessionInfo? _selectedSession;

    public MusicViewModel()
    {
        PlayPause = new AsyncRelayCommand(() =>
            App.Media?.TogglePlayPauseAsync() ?? System.Threading.Tasks.Task.CompletedTask);
        Next = new AsyncRelayCommand(() =>
            App.Media?.NextAsync() ?? System.Threading.Tasks.Task.CompletedTask);
        Previous = new AsyncRelayCommand(() =>
            App.Media?.PreviousAsync() ?? System.Threading.Tasks.Task.CompletedTask);
        Seek = new RelayCommand(parameter =>
        {
            if (parameter is double percent &&
                App.Media?.Current.Duration > TimeSpan.Zero)
            {
                var target = TimeSpan.FromSeconds(
                    App.Media.Current.Duration.TotalSeconds * percent / 100.0);
                _ = App.Media.SeekAsync(target);
            }
        });
    }

    public string Heading => "Музыка";
    public string Subheading => "Системные медиасессии Windows";

    public ImageSource? Cover => _cover;
    public string TrackTitle => _title;
    public string TrackArtist => _artist;
    public string Album => _album;
    public string TrackSource => _source;
    public bool IsPlaying => _isPlaying;
    public bool ShowProgress => _showProgress;
    public double Progress => _progress;
    public string PositionText => _positionText;
    public string DurationText => _durationText;
    public bool HasSession => _title != "Ничего не играет";

    public double Volume
    {
        get => _volume;
        set
        {
            if (SetProperty(ref _volume, value))
                App.Audio?.SetVolume((float)(value / 100.0));
        }
    }

    public int SourceMode
    {
        get => _sourceMode;
        set
        {
            if (!SetProperty(ref _sourceMode, value)) return;

            App.Settings.Current.MediaSourceMode = (MediaSourceMode)value;
            App.Settings.Save();

            App.Media?.Configure((MediaSourceMode)value,
                App.Settings.Current.MediaSourceId);
            _ = App.Media?.RefreshAsync();
        }
    }

    public ObservableCollection<MediaSessionInfo> Sessions { get; } = new();

    public MediaSessionInfo? SelectedSession
    {
        get => _selectedSession;
        set
        {
            if (!SetProperty(ref _selectedSession, value) || value is null)
                return;

            App.Settings.Current.MediaSourceMode =
                MediaSourceMode.SpecificSession;
            App.Settings.Current.MediaSourceId = value.Id;
            _sourceMode = (int)MediaSourceMode.SpecificSession;
            OnPropertyChanged(nameof(SourceMode));
            App.Settings.Save();

            App.Media?.Configure(MediaSourceMode.SpecificSession, value.Id);
            _ = App.Media?.RefreshAsync();
        }
    }

    public AsyncRelayCommand PlayPause { get; }
    public AsyncRelayCommand Next { get; }
    public AsyncRelayCommand Previous { get; }
    public RelayCommand Seek { get; }

    public string DeviceAName => App.Audio?.DeviceA?.Name ?? "Устройство A";
    public string DeviceBName => App.Audio?.DeviceB?.Name ?? "Устройство B";

    public void SwitchA() => App.Audio?.SwitchABTo(true);
    public void SwitchB() => App.Audio?.SwitchABTo(false);

    public void Attach()
    {
        if (App.Media is not null)
        {
            App.Media.MediaChanged += OnMedia;
            App.Media.SessionsChanged += OnSessions;
            OnMedia(App.Media.Current);
            OnSessions();
        }

        if (App.Audio is not null)
        {
            App.Audio.VolumeChanged += OnVolume;
            OnVolume();
        }

        _sourceMode = (int)App.Settings.Current.MediaSourceMode;
        OnPropertyChanged(nameof(SourceMode));
        OnPropertyChanged(nameof(DeviceAName));
        OnPropertyChanged(nameof(DeviceBName));
    }

    public void Detach()
    {
        if (App.Media is not null)
        {
            App.Media.MediaChanged -= OnMedia;
            App.Media.SessionsChanged -= OnSessions;
        }

        if (App.Audio is not null)
            App.Audio.VolumeChanged -= OnVolume;
    }

    private void OnVolume()
    {
        _volume = (App.Audio?.Volume ?? 1f) * 100;
        OnPropertyChanged(nameof(Volume));
    }

    private void OnSessions()
    {
        Sessions.Clear();
        if (App.Media is null) return;

        foreach (var session in App.Media.Sessions)
            Sessions.Add(session);

        if (string.IsNullOrEmpty(App.Settings.Current.MediaSourceId))
            _selectedSession = null;
        else
            _selectedSession = Sessions.FirstOrDefault(s =>
                s.Id == App.Settings.Current.MediaSourceId);

        OnPropertyChanged(nameof(SelectedSession));
    }

    private async System.Threading.Tasks.Task LoadCoverAsync(string? path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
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
        _artist = snapshot.Artist;
        _album = snapshot.Album;
        _source = snapshot.AppName;
        _isPlaying = snapshot.IsPlaying;
        _showProgress = snapshot.TimelineSupported &&
                        snapshot.Duration > TimeSpan.Zero;
        _progress = snapshot.Duration > TimeSpan.Zero
            ? snapshot.Position.TotalSeconds /
              snapshot.Duration.TotalSeconds * 100
            : 0;
        _positionText = MediaNames.FormatTime(snapshot.Position);
        _durationText = MediaNames.FormatTime(snapshot.Duration);

        OnPropertyChanged(nameof(TrackTitle));
        OnPropertyChanged(nameof(TrackArtist));
        OnPropertyChanged(nameof(Album));
        OnPropertyChanged(nameof(TrackSource));
        OnPropertyChanged(nameof(IsPlaying));
        OnPropertyChanged(nameof(ShowProgress));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(PositionText));
        OnPropertyChanged(nameof(DurationText));
        OnPropertyChanged(nameof(HasSession));

        _ = LoadCoverAsync(snapshot.CoverPath);
    }
}
