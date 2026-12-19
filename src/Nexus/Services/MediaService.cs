using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using NexusDesktop.Models;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace NexusDesktop.Services;

/// <summary>
/// Reads and controls Windows Global System Media Transport Controls
/// sessions (Spotify, Yandex Music, VK Music in browsers, ...).
/// </summary>
public sealed class MediaService : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, string> _coverCache = new();
    private readonly string _coverFolder;

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private SynchronizationContext? _context;
    private System.Threading.Timer? _positionTimer;
    private MediaSourceMode _mode = MediaSourceMode.Auto;
    private string? _specificId;
    private bool _disposed;

    public MediaService(string cacheRoot)
    {
        _coverFolder = Path.Combine(cacheRoot, "Covers");
    }

    public MediaSnapshot Current { get; private set; } = MediaSnapshot.Empty;
    public List<MediaSessionInfo> Sessions { get; private set; } = new();

    public event Action<MediaSnapshot>? MediaChanged;
    public event Action? SessionsChanged;

    public void Configure(MediaSourceMode mode, string? specificId)
    {
        _mode = mode;
        _specificId = specificId;
    }

    public async Task InitializeAsync()
    {
        _context = SynchronizationContext.Current;

        try
        {
            _manager =
                await GlobalSystemMediaTransportControlsSessionManager
                    .RequestAsync();

            _manager.SessionsChanged += OnSessionsChanged;
            _manager.CurrentSessionChanged += OnCurrentSessionChanged;

            AttachSession(_manager.GetCurrentSession());

            RefreshSessions();
            await UpdateAsync();

            _positionTimer = new System.Threading.Timer(
                _ => OnPositionTick(), null, 1000, 1000);
        }
        catch
        {
            Publish(snapshot =>
            {
                snapshot.HasSession = false;
                snapshot.AppName = "";
            });
        }
    }

    private void OnSessionsChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        GlobalSystemMediaTransportControlsSessionSessionsChangedEventArgs args)
    {
        RefreshSessions();
        AttachSession(PickSession());
        _ = UpdateAsync();
    }

    private void OnCurrentSessionChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        GlobalSystemMediaTransportControlsSessionCurrentSessionChangedEventArgs args)
    {
        AttachSession(PickSession());
        _ = UpdateAsync();
    }

    private void OnMediaPropertiesChanged(
        GlobalSystemMediaTransportControlsSession sender,
        GlobalSystemMediaTransportControlsSessionMediaPropertiesChangedEventArgs args)
    {
        _ = UpdateAsync();
    }

    private void OnPlaybackInfoChanged(
        GlobalSystemMediaTransportControlsSession sender,
        GlobalSystemMediaTransportControlsSessionPlaybackInfoChangedEventArgs args)
    {
        _ = UpdateAsync();
    }

    private void OnTimelineChanged(
        GlobalSystemMediaTransportControlsSession sender,
        GlobalSystemMediaTransportControlsSessionTimelinePropertiesChangedEventArgs args)
    {
        Publish(snapshot =>
        {
            var timeline = sender.GetTimelineProperties();
            snapshot.Position = timeline.Position;
            snapshot.Duration = timeline.EndTime > timeline.StartTime
                ? timeline.EndTime - timeline.StartTime
                : TimeSpan.Zero;
        });
    }

    private void AttachSession(GlobalSystemMediaTransportControlsSession? session)
    {
        if (ReferenceEquals(_session, session)) return;

        if (_session is not null)
        {
            _session.MediaPropertiesChanged -= OnMediaPropertiesChanged;
            _session.PlaybackInfoChanged -= OnPlaybackInfoChanged;
            _session.TimelinePropertiesChanged -= OnTimelineChanged;
        }

        _session = session;

        if (_session is not null)
        {
            _session.MediaPropertiesChanged += OnMediaPropertiesChanged;
            _session.PlaybackInfoChanged += OnPlaybackInfoChanged;
            _session.TimelinePropertiesChanged += OnTimelineChanged;
        }
    }

    /// <summary>Chooses the session according to the user source mode.</summary>
    private GlobalSystemMediaTransportControlsSession? PickSession()
    {
        if (_manager is null) return null;

        IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions =
            _manager.GetSessions();

        switch (_mode)
        {
            case MediaSourceMode.SpecificSession when
                !string.IsNullOrEmpty(_specificId):
            {
                var exact = sessions.FirstOrDefault(s =>
                    string.Equals(s.SourceAppUserModelId, _specificId,
                        StringComparison.OrdinalIgnoreCase));
                return exact ?? _manager.GetCurrentSession();
            }

            case MediaSourceMode.SpotifyPriority:
            {
                var spotify = sessions.FirstOrDefault(s =>
                    s.SourceAppUserModelId.Contains("spotify",
                        StringComparison.OrdinalIgnoreCase));
                return spotify ?? _manager.GetCurrentSession();
            }

            case MediaSourceMode.YandexPriority:
            {
                var yandex = sessions.FirstOrDefault(s =>
                    s.SourceAppUserModelId.Contains("yandex",
                        StringComparison.OrdinalIgnoreCase) ||
                    s.SourceAppUserModelId.Contains("яндекс",
                        StringComparison.OrdinalIgnoreCase));
                return yandex ?? _manager.GetCurrentSession();
            }

            default:
                return _manager.GetCurrentSession() ?? sessions.FirstOrDefault();
        }
    }

    private void RefreshSessions()
    {
        var list = new List<MediaSessionInfo>();

        if (_manager is not null)
        {
            foreach (var s in _manager.GetSessions())
            {
                try
                {
                    var info = new MediaSessionInfo
                    {
                        Id = s.SourceAppUserModelId ?? "",
                        AppId = s.SourceAppUserModelId ?? "",
                        AppName = MediaNames.FriendlyName(s.SourceAppUserModelId)
                    };

                    var playback = s.GetPlaybackInfo();
                    info.IsPlaying = playback.PlaybackStatus ==
                        GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

                    list.Add(info);
                }
                catch { }
            }
        }

        Sessions = list;
        RaiseSessionsChanged();
    }

    private void RaiseSessionsChanged() => Post(() => SessionsChanged?.Invoke());

    private async Task UpdateAsync()
    {
        if (_disposed) return;
        if (!await _gate.WaitAsync(0)) return;

        try
        {
            var session = PickSession();
            AttachSession(session);

            if (session is null)
            {
                Publish(s =>
                {
                    s.HasSession = false;
                    s.Title = "";
                    s.Artist = "";
                    s.AppName = "";
                    s.AppId = "";
                    s.IsPlaying = false;
                    s.CoverPath = null;
                    s.CanGoNext = false;
                    s.CanGoPrevious = false;
                    s.CanTogglePlayPause = false;
                    s.CanSeek = false;
                    s.TimelineSupported = false;
                });
                return;
            }

            var props = await session.TryGetMediaPropertiesAsync();
            var playback = session.GetPlaybackInfo();

            string title = string.IsNullOrWhiteSpace(props.Title)
                ? "Без названия" : props.Title;
            string artist = props.Artist ?? "";
            string album = props.AlbumTitle ?? "";
            string appId = session.SourceAppUserModelId ?? "";
            string appName = MediaNames.FriendlyName(appId);

            bool playing = playback.PlaybackStatus ==
                GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            TimeSpan position = TimeSpan.Zero;
            TimeSpan duration = TimeSpan.Zero;
            bool timelineSupported = false;

            try
            {
                var timeline = session.GetTimelineProperties();
                position = timeline.Position;
                duration = timeline.EndTime > timeline.StartTime
                    ? timeline.EndTime - timeline.StartTime
                    : TimeSpan.Zero;
                timelineSupported = duration > TimeSpan.Zero;
            }
            catch { }

            string coverKey = $"{appId}|{title}|{artist}|{album}";
            string? cover = await LoadCoverAsync(session, coverKey);

            if (_disposed) return;

            Publish(s =>
            {
                s.HasSession = true;
                s.Title = title;
                s.Artist = artist;
                s.Album = album;
                s.AppId = appId;
                s.AppName = appName;
                s.IsPlaying = playing;
                s.Position = position;
                s.Duration = duration;
                s.TimelineSupported = timelineSupported;
                s.CoverPath = cover;
                s.CanGoNext = playback.IsNextEnabled;
                s.CanGoPrevious = playback.IsPreviousEnabled;
                s.CanTogglePlayPause =
                    playback.IsPauseEnabled || playback.IsPlayEnabled;
                s.CanSeek = timelineSupported;
            });
        }
        catch { }
        finally
        {
            _gate.Release();
        }
    }

    private void OnPositionTick()
    {
        if (_disposed) return;

        var session = _session;
        if (session is null) return;

        try
        {
            if (session.GetPlaybackInfo().PlaybackStatus !=
                GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                return;

            var timeline = session.GetTimelineProperties();
            Publish(s =>
            {
                s.Position = timeline.Position;
                if (timeline.EndTime > timeline.StartTime)
                    s.Duration = timeline.EndTime - timeline.StartTime;
            });
        }
        catch { }
    }

    /// <summary>
    /// Loads album art from the media session, caches it on disk and
    /// returns the cache path (or null when art is unavailable).
    /// </summary>
    private async Task<string?> LoadCoverAsync(
        GlobalSystemMediaTransportControlsSession session, string key)
    {
        if (_coverCache.TryGetValue(key, out var cached))
            return File.Exists(cached) ? cached : null;

        try
        {
            var props = await session.TryGetMediaPropertiesAsync();
            if (props.Thumbnail is null) return null;

            using var stream = await props.Thumbnail.OpenReadAsync();
            if (stream.Size == 0 || stream.Size > 20 * 1024 * 1024)
                return null;

            var reader = new DataReader(stream);
            await reader.LoadAsync((uint)stream.Size);
            var bytes = new byte[stream.Size];
            reader.ReadBytes(bytes);
            reader.DetachStream();

            var ext = DetectImageExtension(bytes);
            if (ext is null) return null;

            Directory.CreateDirectory(_coverFolder);
            string hash;
            using (var sha = SHA1.Create())
                hash = Convert.ToHexString(sha.ComputeHash(
                    System.Text.Encoding.UTF8.GetBytes(key)))[..24];

            var path = Path.Combine(_coverFolder, hash + ext);
            if (!File.Exists(path))
                await File.WriteAllBytesAsync(path, bytes);

            _coverCache[key] = path;
            return path;
        }
        catch
        {
            return null;
        }
    }

    private static string? DetectImageExtension(byte[] bytes)
    {
        if (bytes.Length > 3 && bytes[0] == 0xFF && bytes[1] == 0xD8)
            return ".jpg";
        if (bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 0x50)
            return ".png";
        if (bytes.Length > 12 && bytes[0] == 'R' && bytes[1] == 'I' &&
            bytes[2] == 'F' && bytes[8] == 'W' && bytes[9] == 'E')
            return ".webp";
        if (bytes.Length > 6 && bytes[0] == 'G' && bytes[1] == 'I' &&
            bytes[2] == 'F')
            return ".gif";
        return null;
    }

    // ------------------------------------------------------------------
    // Commands
    // ------------------------------------------------------------------

    public async Task NextAsync()
    {
        try
        {
            var session = PickSession();
            if (session is not null && session.GetPlaybackInfo().IsNextEnabled)
                await session.TrySkipNextAsync();
            await UpdateAsync();
        }
        catch { }
    }

    public async Task PreviousAsync()
    {
        try
        {
            var session = PickSession();
            if (session is not null &&
                session.GetPlaybackInfo().IsPreviousEnabled)
                await session.TrySkipPreviousAsync();
            await UpdateAsync();
        }
        catch { }
    }

    public async Task TogglePlayPauseAsync()
    {
        try
        {
            var session = PickSession();
            if (session is null) return;

            var info = session.GetPlaybackInfo();
            if (info.IsPauseEnabled || info.IsPlayEnabled)
                await session.TryTogglePlayPauseAsync();

            await UpdateAsync();
        }
        catch { }
    }

    public async Task SeekAsync(TimeSpan position)
    {
        try
        {
            var session = PickSession();
            if (session is null) return;

            var timeline = session.GetTimelineProperties();
            var duration = timeline.EndTime > timeline.StartTime
                ? timeline.EndTime - timeline.StartTime
                : TimeSpan.Zero;

            if (duration <= TimeSpan.Zero) return;

            var target = position < TimeSpan.Zero
                ? TimeSpan.Zero
                : position > duration ? duration : position;

            await session.TryChangePlaybackPositionAsync(
                target.TotalSeconds);
            await UpdateAsync();
        }
        catch { }
    }

    /// <summary>Refreshes session metadata (used after external changes).</summary>
    public Task RefreshAsync() => UpdateAsync();

    // ------------------------------------------------------------------
    // Event plumbing
    // ------------------------------------------------------------------

    private void Publish(Action<MediaSnapshot> mutate)
    {
        if (_disposed) return;

        Post(() =>
        {
            if (_disposed) return;

            var snapshot = Current.Clone();
            mutate(snapshot);
            snapshot.UpdatedAt = DateTimeOffset.UtcNow;
            Current = snapshot;
            MediaChanged?.Invoke(snapshot);
        });
    }

    private void Post(Action action)
    {
        if (_disposed) return;

        var context = _context;
        if (context is null)
        {
            action();
            return;
        }

        context.Post(_ => action(), null);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _positionTimer?.Dispose();

        if (_session is not null)
        {
            _session.MediaPropertiesChanged -= OnMediaPropertiesChanged;
            _session.PlaybackInfoChanged -= OnPlaybackInfoChanged;
            _session.TimelinePropertiesChanged -= OnTimelineChanged;
        }

        if (_manager is not null)
        {
            try
            {
                _manager.SessionsChanged -= OnSessionsChanged;
                _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
            }
            catch { }
        }

        _gate.Dispose();
    }
}
