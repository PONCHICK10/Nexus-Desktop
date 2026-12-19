using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using NexusDesktop.Models;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace NexusDesktop.Services;

/// <summary>Результат последней команды медиасервиса (диагностика).</summary>
public sealed record MediaCommandResult(
    string Command, bool Success, string Detail, DateTime At)
{
    public override string ToString() =>
        $"{At:HH:mm:ss} {Command}: {(Success ? "OK" : "FAIL")} {Detail}";
}

/// <summary>Снимок состояния для страницы диагностики.</summary>
public sealed record MediaDiagnostics(
    bool Initialized,
    string? LastError,
    int SessionsCount,
    string? SelectedAppId,
    string? SelectedAppName,
    bool SelectedIsPlaying,
    bool CanTogglePlayPause,
    bool CanNext,
    bool CanPrevious,
    bool CanSeek,
    MediaCommandResult? LastCommand,
    string? CurrentSessionAppId,
    string? AttachedSessionAppId,
    DateTime StartedAt);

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
    private System.Threading.Timer? _positionTimer;
    private System.Threading.Timer? _retryTimer;
    private MediaSourceMode _mode = MediaSourceMode.Auto;
    private string? _specificId;
    private bool _disposed;
    private bool _managerSubscribed;
    private volatile bool _pendingUpdate;
    private int _retryCount;
    private DateTime _startedAt = DateTime.Now;
    private DateTime _lastTickErrorLog = DateTime.MinValue;

    public MediaService(string cacheRoot)
    {
        _coverFolder = Path.Combine(cacheRoot, "Covers");
    }

    public MediaSnapshot Current { get; private set; } = MediaSnapshot.Empty;
    public List<MediaSessionInfo> Sessions { get; private set; } = new();

    /// <summary>Успешно ли получили менеджер медиасессий.</summary>
    public bool IsInitialized { get; private set; }

    /// <summary>Последняя ошибка инициализации (null — ошибки не было).</summary>
    public string? LastError { get; private set; }

    /// <summary>Результат последней команды (диагностика).</summary>
    public MediaCommandResult? LastCommand { get; private set; }

    /// <summary>Момент старта сервиса (диагностика).</summary>
    public DateTime StartedAt => _startedAt;

    public event Action<MediaSnapshot>? MediaChanged;
    public event Action? SessionsChanged;

    public void Configure(MediaSourceMode mode, string? specificId)
    {
        _mode = mode;
        _specificId = specificId;
    }

    public async Task InitializeAsync()
    {
        try
        {
            await RequestManagerAsync();
        }
        catch (Exception ex)
        {
            IsInitialized = false;
            LastError = ex.Message;
            DiagnosticLog.Error("Media",
                "Ошибка инициализации Windows.Media.Control", ex);
            Publish(s =>
            {
                s.HasSession = false;
                s.AppName = "";
            });
            ScheduleInitRetry();
        }
    }

    /// <summary>
    /// Получение менеджера может упасть, если компонент ещё не готов —
    /// повторяем до 10 раз с интервалом 5 секунд.
    /// </summary>
    private void ScheduleInitRetry()
    {
        if (_disposed || _retryCount >= 10) return;
        _retryTimer?.Dispose();
        _retryTimer = new System.Threading.Timer(async _ =>
        {
            if (_disposed || _retryCount >= 10) return;
            _retryCount++;
            DiagnosticLog.Info("Media",
                $"Повтор инициализации медиасервиса #{_retryCount}");
            try
            {
                await RequestManagerAsync();
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                DiagnosticLog.Error("Media",
                    "Повтор инициализации не удался", ex);
            }
        }, null, 5000, Timeout.Infinite);
    }

    /// <summary>
    /// Ручной перезапуск (кнопка диагностики): свежий менеджер сессий,
    /// подписки сервиса и его потребителей сохраняются.
    /// </summary>
    public void RestartInitialization()
    {
        if (_disposed) return;
        _retryCount = 0;
        IsInitialized = false;
        DiagnosticLog.Info("Media", "Ручной перезапуск медиа-сервиса");
        _ = InitializeAsync();
    }

    private async Task RequestManagerAsync()
    {
        // Отписываемся от прежнего менеджера, чтобы не дублировать
        // события после перезапуска.
        if (_manager is not null && _managerSubscribed)
        {
            try
            {
                _manager.SessionsChanged -= OnSessionsChanged;
                _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
            }
            catch
            {
                // Игнорируем.
            }
            _managerSubscribed = false;
        }

        _manager =
            await GlobalSystemMediaTransportControlsSessionManager
                .RequestAsync();

        if (!_managerSubscribed)
        {
            _manager.SessionsChanged += OnSessionsChanged;
            _manager.CurrentSessionChanged += OnCurrentSessionChanged;
            _managerSubscribed = true;
        }

        AttachSession(_manager.GetCurrentSession());

        RefreshSessions();
        await UpdateAsync();

        _positionTimer ??= new System.Threading.Timer(
            _ => OnPositionTick(), null, 1000, 1000);

        IsInitialized = true;
        LastError = null;
        _startedAt = DateTime.Now;
        DiagnosticLog.Info("Media",
            "Менеджер медиасессий инициализирован");
    }

    private void OnSessionsChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        SessionsChangedEventArgs args)
    {
        RefreshSessions();
        AttachSession(PickSession());
        _ = UpdateAsync();
    }

    private void OnCurrentSessionChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        CurrentSessionChangedEventArgs args)
    {
        // PickSession с правилом keep-alive: после Pause не переключаемся
        // на чужую сессию, пока наша жива и новая не играет.
        AttachSession(PickSession());
        _ = UpdateAsync();
    }

    private void OnMediaPropertiesChanged(
        GlobalSystemMediaTransportControlsSession sender,
        MediaPropertiesChangedEventArgs args)
    {
        _ = UpdateAsync();
    }

    private void OnPlaybackInfoChanged(
        GlobalSystemMediaTransportControlsSession sender,
        PlaybackInfoChangedEventArgs args)
    {
        _ = UpdateAsync();
    }

    private void OnTimelineChanged(
        GlobalSystemMediaTransportControlsSession sender,
        TimelinePropertiesChangedEventArgs args)
    {
        Publish(snapshot =>
        {
            try
            {
                var timeline = sender.GetTimelineProperties();
                snapshot.Position = timeline.Position;
                snapshot.Duration = timeline.EndTime > timeline.StartTime
                    ? timeline.EndTime - timeline.StartTime
                    : TimeSpan.Zero;
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn("Media",
                    "TimelineProperties: " + ex.Message);
            }
        });
    }

    private void AttachSession(GlobalSystemMediaTransportControlsSession? session)
    {
        if (SameSession(_session, session)) return;

        if (_session is not null)
        {
            try
            {
                _session.MediaPropertiesChanged -= OnMediaPropertiesChanged;
                _session.PlaybackInfoChanged -= OnPlaybackInfoChanged;
                _session.TimelinePropertiesChanged -= OnTimelineChanged;
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn("Media",
                    "Отписка от сессии: " + ex.Message);
            }
        }

        _session = session;

        if (_session is not null)
        {
            try
            {
                _session.MediaPropertiesChanged += OnMediaPropertiesChanged;
                _session.PlaybackInfoChanged += OnPlaybackInfoChanged;
                _session.TimelinePropertiesChanged += OnTimelineChanged;
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn("Media",
                    "Подписка на сессию: " + ex.Message);
            }
        }
    }

    /// <summary>
    /// Сравнение сессий: WinRT может возвращать разные обёртки одного и
    /// того же источника, поэтому сверяемся и по SourceAppUserModelId.
    /// </summary>
    private static bool SameSession(
        GlobalSystemMediaTransportControlsSession? a,
        GlobalSystemMediaTransportControlsSession? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;
        try
        {
            return string.Equals(a.SourceAppUserModelId,
                b.SourceAppUserModelId, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Chooses the session according to the user source mode.
    /// Keep-alive: живая выбранная сессия не отбирается, пока она
    /// остаётся лучшим кандидатом (пауза не теряет трек).
    /// </summary>
    private GlobalSystemMediaTransportControlsSession? PickSession()
    {
        if (_manager is null) return null;

        IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions;
        try
        {
            sessions = _manager.GetSessions();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Warn("Media", "GetSessions: " + ex.Message);
            return _session;
        }

        // Предпочтительный кандидат по режиму.
        GlobalSystemMediaTransportControlsSession? preferred = _mode switch
        {
            MediaSourceMode.SpecificSession when
                !string.IsNullOrEmpty(_specificId) =>
                sessions.FirstOrDefault(s =>
                    string.Equals(s.SourceAppUserModelId, _specificId,
                        StringComparison.OrdinalIgnoreCase)),
            MediaSourceMode.SpotifyPriority =>
                sessions.FirstOrDefault(s =>
                    s.SourceAppUserModelId.Contains("spotify",
                        StringComparison.OrdinalIgnoreCase)),
            MediaSourceMode.YandexPriority =>
                sessions.FirstOrDefault(s =>
                    s.SourceAppUserModelId.Contains("yandex",
                        StringComparison.OrdinalIgnoreCase) ||
                    s.SourceAppUserModelId.Contains("яндекс",
                        StringComparison.OrdinalIgnoreCase)),
            _ => BestCurrentSession(sessions)
        };

        // Keep-alive: наша сессия жива и не хуже предпочтительной —
        // остаёмся на ней (после Pause тот же трек продолжает работать).
        if (_session is not null &&
            sessions.Any(s => SameSession(s, _session)) &&
            (preferred is null || SameSession(preferred, _session)))
            return _session;

        if (_mode == MediaSourceMode.Auto && preferred is null)
            return sessions.FirstOrDefault();

        return preferred ?? _manager.GetCurrentSession() ??
               sessions.FirstOrDefault();
    }

    /// <summary>
    /// Для Auto: следуем за текущей сессией Windows, но не переключаемся
    /// с живой выбранной на неигрывающую (браузер забирает фокус после
    /// Pause) — переключаемся только если новая реально играет.
    /// </summary>
    private GlobalSystemMediaTransportControlsSession? BestCurrentSession(
        IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions)
    {
        GlobalSystemMediaTransportControlsSession? current;
        try
        {
            current = _manager?.GetCurrentSession();
        }
        catch
        {
            return null;
        }

        if (current is null) return null;
        if (SameSession(current, _session)) return current;

        try
        {
            var playing = current.GetPlaybackInfo()?.PlaybackStatus ==
                GlobalSystemMediaTransportControlsSessionPlaybackStatus
                    .Playing;
            if (!playing) return null; // не играет — не отбираем нашу
        }
        catch
        {
            return null;
        }

        return current;
    }

    private void RefreshSessions()
    {
        var list = new List<MediaSessionInfo>();

        if (_manager is not null)
        {
            IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions;
            try
            {
                sessions = _manager.GetSessions();
            }
            catch (Exception ex)
            {
                DiagnosticLog.Warn("Media",
                    "RefreshSessions/GetSessions: " + ex.Message);
                Sessions = list;
                RaiseSessionsChanged();
                return;
            }

            foreach (var s in sessions)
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
                catch (Exception ex)
                {
                    DiagnosticLog.Warn("Media",
                        "Сессия недоступна: " + ex.Message);
                }
            }
        }

        Sessions = list;
        RaiseSessionsChanged();
    }

    private void RaiseSessionsChanged() => Post(() => SessionsChanged?.Invoke());

    /// <summary>
    /// Обновление снимка. Если предыдущее ещё выполняется — ставим флаг
    /// повтора: ни одно обновление не теряется (раньше гейт с WaitAsync(0)
    /// молча отбрасывал апдейты).
    /// </summary>
    private async Task UpdateAsync()
    {
        if (_disposed) return;

        if (!await _gate.WaitAsync(0))
        {
            _pendingUpdate = true;
            return;
        }

        try
        {
            await UpdateCoreAsync();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error("Media", "Ошибка обновления снимка", ex);
        }
        finally
        {
            try { _gate.Release(); } catch { /* disposed */ }
        }

        if (_pendingUpdate && !_disposed)
        {
            _pendingUpdate = false;
            _ = UpdateAsync();
        }
    }

    private async Task UpdateCoreAsync()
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

        // Сессия, к которой подписаны сейчас (для проверки устаревших
        // асинхронных результатов после переключения).
        var attached = _session;

        GlobalSystemMediaTransportControlsSessionMediaProperties props;
        try
        {
            props = await session.TryGetMediaPropertiesAsync();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Warn("Media",
                "TryGetMediaPropertiesAsync: " + ex.Message);
            props = null!;
        }

        if (_disposed) return;

        // Сессия сменилась, пока ждали — результат устарел.
        if (!SameSession(attached, _session)) return;

        GlobalSystemMediaTransportControlsSessionPlaybackInfo playback;
        try
        {
            playback = session.GetPlaybackInfo();
        }
        catch (Exception ex)
        {
            DiagnosticLog.Warn("Media", "GetPlaybackInfo: " + ex.Message);
            return;
        }

        string title = string.IsNullOrWhiteSpace(props?.Title)
            ? "Без названия" : props!.Title;
        string artist = props?.Artist ?? "";
        string album = props?.AlbumTitle ?? "";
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
        catch (Exception ex)
        {
            DiagnosticLog.Warn("Media",
                "GetTimelineProperties: " + ex.Message);
        }

        string coverKey = $"{appId}|{title}|{artist}|{album}";
        string? cover = await LoadCoverAsync(session, coverKey);

        if (_disposed) return;
        if (!SameSession(attached, _session)) return;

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
            var controls = playback.Controls;
            s.CanGoNext = controls.IsNextEnabled;
            s.CanGoPrevious = controls.IsPreviousEnabled;
            s.CanTogglePlayPause =
                controls.IsPauseEnabled || controls.IsPlayEnabled;
            s.CanSeek = timelineSupported;
        });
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
        catch (Exception ex)
        {
            // Тик раз в секунду — логируем не чаще одного раза в 30 секунд,
            // чтобы не раздувать журнал.
            if ((DateTime.Now - _lastTickErrorLog).TotalSeconds >= 30)
            {
                _lastTickErrorLog = DateTime.Now;
                DiagnosticLog.Warn("Media",
                    "Позиция недоступна: " + ex.Message);
            }
        }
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
        catch (Exception ex)
        {
            DiagnosticLog.Warn("Media", "Обложка: " + ex.Message);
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

    private void SetCommand(string name, bool ok, string detail)
    {
        LastCommand = new MediaCommandResult(name, ok, detail, DateTime.Now);
        if (ok)
            DiagnosticLog.Info("Media", LastCommand.ToString());
        else
            DiagnosticLog.Warn("Media", LastCommand.ToString());
    }

    public async Task NextAsync()
    {
        try
        {
            var session = PickSession();
            if (session is null)
            {
                SetCommand("Next", false, "нет медиасессии");
                return;
            }

            var controls = session.GetPlaybackInfo().Controls;
            if (!controls.IsNextEnabled)
            {
                SetCommand("Next", false,
                    "IsNextEnabled=false — команда не поддерживается");
                return;
            }

            await session.TrySkipNextAsync();
            SetCommand("Next", true, session.SourceAppUserModelId ?? "");
            await UpdateAsync();
        }
        catch (Exception ex)
        {
            SetCommand("Next", false, ex.Message);
            DiagnosticLog.Error("Media", "Next", ex);
        }
    }

    public async Task PreviousAsync()
    {
        try
        {
            var session = PickSession();
            if (session is null)
            {
                SetCommand("Previous", false, "нет медиасессии");
                return;
            }

            var controls = session.GetPlaybackInfo().Controls;
            if (!controls.IsPreviousEnabled)
            {
                SetCommand("Previous", false,
                    "IsPreviousEnabled=false — команда не поддерживается");
                return;
            }

            await session.TrySkipPreviousAsync();
            SetCommand("Previous", true, session.SourceAppUserModelId ?? "");
            await UpdateAsync();
        }
        catch (Exception ex)
        {
            SetCommand("Previous", false, ex.Message);
            DiagnosticLog.Error("Media", "Previous", ex);
        }
    }

    public async Task TogglePlayPauseAsync()
    {
        try
        {
            var session = PickSession();
            if (session is null)
            {
                SetCommand("TogglePlayPause", false, "нет медиасессии");
                return;
            }

            var info = session.GetPlaybackInfo();
            var isPlaying = info.PlaybackStatus ==
                GlobalSystemMediaTransportControlsSessionPlaybackStatus
                    .Playing;
            var enabled = isPlaying
                ? info.Controls.IsPauseEnabled
                : info.Controls.IsPlayEnabled;

            if (!enabled)
            {
                SetCommand("TogglePlayPause", false,
                    isPlaying
                        ? "IsPauseEnabled=false — пауза не поддерживается"
                        : "IsPlayEnabled=false — воспроизведение не поддерживается");
                return;
            }

            await session.TryTogglePlayPauseAsync();
            SetCommand("TogglePlayPause", true,
                session.SourceAppUserModelId ?? "");
            await UpdateAsync();
        }
        catch (Exception ex)
        {
            SetCommand("TogglePlayPause", false, ex.Message);
            DiagnosticLog.Error("Media", "TogglePlayPause", ex);
        }
    }

    public async Task SeekAsync(TimeSpan position)
    {
        try
        {
            var session = PickSession();
            if (session is null)
            {
                SetCommand("Seek", false, "нет медиасессии");
                return;
            }

            var timeline = session.GetTimelineProperties();
            var duration = timeline.EndTime > timeline.StartTime
                ? timeline.EndTime - timeline.StartTime
                : TimeSpan.Zero;

            if (duration <= TimeSpan.Zero)
            {
                SetCommand("Seek", false,
                    "перемотка не поддерживается (нет таймлайна)");
                return;
            }

            var target = position < TimeSpan.Zero
                ? TimeSpan.Zero
                : position > duration ? duration : position;

            // WinRT expects position in 100-nanosecond units (ticks).
            await session.TryChangePlaybackPositionAsync(target.Ticks);
            SetCommand("Seek", true, target.ToString(@"m\:ss"));
            await UpdateAsync();
        }
        catch (Exception ex)
        {
            SetCommand("Seek", false, ex.Message);
            DiagnosticLog.Error("Media", "Seek", ex);
        }
    }

    /// <summary>Refreshes session metadata (used after external changes).</summary>
    public Task RefreshAsync() => UpdateAsync();

    // ------------------------------------------------------------------
    // Diagnostics
    // ------------------------------------------------------------------

    public MediaDiagnostics GetDiagnostics()
    {
        int count;
        try
        {
            count = _manager?.GetSessions().Count ?? 0;
        }
        catch
        {
            count = 0;
        }

        string? currentId = null;
        try
        {
            currentId = _manager?.GetCurrentSession()?.SourceAppUserModelId;
        }
        catch
        {
            // Нет доступа — оставляем null.
        }

        string? attachedId = null;
        try
        {
            attachedId = _session?.SourceAppUserModelId;
        }
        catch
        {
            // Сессия исчезла.
        }

        var snap = Current;
        return new MediaDiagnostics(
            Initialized: IsInitialized,
            LastError: LastError,
            SessionsCount: count,
            SelectedAppId: snap.HasSession ? snap.AppId : null,
            SelectedAppName: snap.HasSession ? snap.AppName : null,
            SelectedIsPlaying: snap.HasSession && snap.IsPlaying,
            CanTogglePlayPause: snap.CanTogglePlayPause,
            CanNext: snap.CanGoNext,
            CanPrevious: snap.CanGoPrevious,
            CanSeek: snap.CanSeek,
            LastCommand: LastCommand,
            CurrentSessionAppId: currentId,
            AttachedSessionAppId: attachedId,
            StartedAt: StartedAt);
    }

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

    /// <summary>
    /// Диспетчеризация на UI-поток. SynchronizationContext.Current может
    /// быть null (вызов не из UI-контекста) — используем диспетчер WPF
    /// напрямую, иначе обновления не доходили до подписчиков.
    /// </summary>
    private void Post(Action action)
    {
        if (_disposed) return;

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
            return;
        }

        dispatcher.BeginInvoke(action);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _positionTimer?.Dispose();
        _retryTimer?.Dispose();

        if (_session is not null)
        {
            try
            {
                _session.MediaPropertiesChanged -= OnMediaPropertiesChanged;
                _session.PlaybackInfoChanged -= OnPlaybackInfoChanged;
                _session.TimelinePropertiesChanged -= OnTimelineChanged;
            }
            catch
            {
                // Игнорируем.
            }
        }

        if (_manager is not null && _managerSubscribed)
        {
            try
            {
                _manager.SessionsChanged -= OnSessionsChanged;
                _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
            }
            catch
            {
                // Игнорируем.
            }
        }

        try { _gate.Dispose(); } catch { /* disposed */ }
    }
}
