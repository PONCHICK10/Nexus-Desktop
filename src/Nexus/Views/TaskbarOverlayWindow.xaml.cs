using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
/// Transparent mini-player positioned inside the free area of the
/// standard Windows 11 taskbar. Fully click-through outside visible
/// elements, never steals focus, never appears in Alt+Tab.
/// </summary>
public partial class TaskbarOverlayWindow : Window
{
    private readonly DispatcherTimer _maintenance;
    private readonly uint _taskbarCreatedMessage;

    private IntPtr _hwnd;
    private HwndSource? _source;
    private TaskbarInfo _lastTaskbar;
    private (double X, double Y, double W, double H)? _lastLayout;
    private string? _coverPath;
    private DateTime? _pausedSince;
    private bool _attached;
    private Storyboard? _marquee;
    private PlayerPopupWindow? _popup;

    /// <summary>Режим предпросмотра тестового плеера (без медиасессии).</summary>
    public static bool PreviewMode { get; private set; }

    /// <summary>Последняя причина скрытия/показа (для диагностики).</summary>
    public string LastHideReason { get; private set; } = "окно ещё не создавалось";

    /// <summary>Последний рассчитанный rect (физ px) — для диагностики.</summary>
    public (double X, double Y, double W, double H)? LastLayout => _lastLayout;

    /// <summary>Создано ли окно (handle получен) — для диагностики.</summary>
    public bool HasWindowHandle => _hwnd != IntPtr.Zero;

    /// <summary>HWND окна — для диагностики стилей (WS_EX_*).</summary>
    public IntPtr Handle => _hwnd;

    /// <summary>
    /// Включить/выключить предпросмотр тестового плеера: явно
    /// обозначенные условные данные, кнопки кликабельны без сессии.
    /// </summary>
    public static void SetPreviewMode(bool enabled)
    {
        PreviewMode = enabled;
        DiagnosticLog.Info("MiniPlayer", enabled
            ? "Включён режим предпросмотра тестового плеера"
            : "Режим предпросмотра выключен");

        var overlay = App.Overlay;
        if (overlay is null)
        {
            // Окно ещё не создавалось (плеер был выключен) — создаём
            // для предпросмотра.
            if (enabled) App.RestartMiniPlayer();
            return;
        }

        overlay.Dispatcher.BeginInvoke(() =>
        {
            overlay.UpdateContent();
            overlay.UpdateVisibility();
        });
    }

    // ------------------------------------------------------------------
    // Тест кликабельности (П3): границы интерактивных элементов,
    // счётчики кликов и трассировка событий мыши.
    // ------------------------------------------------------------------

    /// <summary>Тест-режим включён (статический — из диагностики).</summary>
    public static bool ClickTestMode { get; private set; }

    private static readonly Dictionary<string, int> _clickCounts = new();

    /// <summary>Счётчики кликов по элементам окна (для диагностики).</summary>
    public static IReadOnlyDictionary<string, int> ClickCounts =>
        _clickCounts;

    public static event Action? ClickTestModeChanged;

    /// <summary>
    /// Включить/выключить тест кликабельности: интерактивные области
    /// получают видимые границы, клики считаются и пишутся в журнал.
    /// При выключении границы исчезают полностью.
    /// </summary>
    public static void SetClickTestMode(bool enabled)
    {
        ClickTestMode = enabled;
        if (!enabled) _clickCounts.Clear();

        DiagnosticLog.Info("OverlayMouse", enabled
            ? "Тест кликабельности ВКЛ: границы и счётчики активны"
            : "Тест кликабельности ВЫКЛ: границы скрыты, счётчики сброшены");

        ClickTestModeChanged?.Invoke();

        if (App.Overlay is { } overlay)
            overlay.Dispatcher.BeginInvoke((Action)overlay.ApplyClickTestVisual);
    }

    private static void CountClick(string name)
    {
        _clickCounts.TryGetValue(name, out int value);
        _clickCounts[name] = value + 1;

        if (ClickTestMode)
        {
            DiagnosticLog.Info("OverlayMouse",
                $"Клик {name}: всего {_clickCounts[name]}");
            App.Overlay?.UpdateClickStats();
        }
    }

    private void UpdateClickStats()
    {
        if (ClickStatsText is null) return;

        if (!ClickTestMode)
        {
            ClickStatsText.Visibility = Visibility.Collapsed;
            ClickStatsText.Text = "";
            return;
        }

        var parts = new List<string>();
        foreach (var pair in _clickCounts)
            parts.Add($"{pair.Key}={pair.Value}");

        ClickStatsText.Visibility = Visibility.Visible;
        ClickStatsText.Text = parts.Count == 0
            ? "клики: 0"
            : "клики: " + string.Join("  ", parts);
    }

    /// <summary>Границы теста: видимы только при ClickTestMode.</summary>
    private void ApplyClickTestVisual()
    {
        var outline = ClickTestMode
            ? new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x30))
            : Brushes.Transparent;
        var thickness = new Thickness(ClickTestMode ? 1 : 0);

        PrevButton.BorderBrush = outline;
        PlayButton.BorderBrush = outline;
        NextButton.BorderBrush = outline;
        PrevButton.BorderThickness = thickness;
        PlayButton.BorderThickness = thickness;
        NextButton.BorderThickness = thickness;

        TitleBorder.BorderBrush = outline;
        TitleBorder.BorderThickness = thickness;
        CoverBox.BorderBrush = outline;
        CoverBox.BorderThickness = thickness;

        UpdateClickStats();
    }

    /// <summary>
    /// Трассировка событий мыши (только в тестовом режиме) + счётчик
    /// подтверждённых команд. Не влияет на обработку: не перехватывает
    /// и не моделирует нажатия.
    /// </summary>
    private void WireClickTrace(FrameworkElement element, string name)
    {
        element.MouseEnter += (_, _) =>
        {
            if (ClickTestMode)
                DiagnosticLog.Info("OverlayMouse", $"{name}: MouseEnter");
        };

        element.MouseLeave += (_, _) =>
        {
            if (ClickTestMode)
                DiagnosticLog.Info("OverlayMouse", $"{name}: MouseLeave");
        };

        element.MouseDown += (_, e) =>
        {
            if (ClickTestMode)
                DiagnosticLog.Info("OverlayMouse",
                    $"{name}: MouseDown ({e.ChangedButton})");
        };

        element.MouseUp += (_, e) =>
        {
            if (ClickTestMode)
                DiagnosticLog.Info("OverlayMouse",
                    $"{name}: MouseUp ({e.ChangedButton})");
        };

        if (element is Button button)
        {
            button.Click += (_, _) =>
            {
                if (ClickTestMode)
                    DiagnosticLog.Info("OverlayMouse", $"{name}: Click");
                CountClick(name);
            };
        }
        else
        {
            // Дополнительный обработчик идёт после XAML-обработчика,
            // который ставит Handed=true — считаем через AddHandler
            // с handledEventsToo, чтобы не потерять первый клик.
            element.AddHandler(MouseLeftButtonUpEvent,
                new MouseButtonEventHandler((_, _) => CountClick(name)),
                handledEventsToo: true);
        }
    }

    private void OnClickTestModeChanged()
    {
        Dispatcher.BeginInvoke((Action)ApplyClickTestVisual);
    }

    public TaskbarOverlayWindow()
    {
        InitializeComponent();

        _taskbarCreatedMessage = Native.RegisterWindowMessage("TaskbarCreated");

        _maintenance = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _maintenance.Tick += (_, _) => Maintain();

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;

            Native.AddExStyle(_hwnd, Native.WS_EX_TOOLWINDOW);
            Native.AddExStyle(_hwnd, Native.WS_EX_NOACTIVATE);

            _source = HwndSource.FromHwnd(_hwnd);
            _source?.AddHook(WndProc);

            Reposition();
            UpdateContent();
        };

        Loaded += (_, _) =>
        {
            Attach();
            _maintenance.Start();
            UpdateContent();
            Reposition();
        };

        SizeChanged += (_, _) =>
        {
            if (_lastSnapshot is not null)
                ApplySnapshot(_lastSnapshot);
        };

        Closed += (_, _) =>
        {
            _maintenance.Stop();
            Detach();
            _source?.RemoveHook(WndProc);
            ClickTestModeChanged -= OnClickTestModeChanged;
        };

        MouseWheel += OnMouseWheel;
        // WPF has no dedicated middle-button event: use MouseDown.
        MouseDown += (_, args) =>
        {
            if (args.ChangedButton == MouseButton.Middle)
                App.Audio?.ToggleMute();
        };
        MouseRightButtonUp += (_, _) =>
        {
            App.OpenMain();
            App.Navigate("taskbar");
        };

        // Тест кликабельности: трассируем события мыши по элементам.
        WireClickTrace(CoverBox, "cover");
        WireClickTrace(TitleBorder, "title");
        WireClickTrace(PrevButton, "prev");
        WireClickTrace(PlayButton, "play");
        WireClickTrace(NextButton, "next");
        ClickTestModeChanged += OnClickTestModeChanged;
        if (ClickTestMode) Dispatcher.BeginInvoke((Action)ApplyClickTestVisual);
    }

    // ------------------------------------------------------------------
    // Window messages
    // ------------------------------------------------------------------

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam,
        IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case Native.WM_NCHITTEST:
                handled = true;
                return HitTest(lParam);

            case Native.WM_MOUSEACTIVATE:
                handled = true;
                return new IntPtr(Native.MA_NOACTIVATE);
        }

        if (msg == (int)_taskbarCreatedMessage)
        {
            // Explorer restarted: re-find the taskbar and re-place widgets.
            Dispatcher.BeginInvoke(() =>
            {
                Reposition();
                App.Widgets?.RepositionAll();
            });
        }

        return IntPtr.Zero;
    }

    private IntPtr HitTest(IntPtr lParam)
    {
        int x = (short)(lParam.ToInt32() & 0xFFFF);
        int y = (short)((lParam.ToInt32() >> 16) & 0xFFFF);

        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget is null)
            return new IntPtr(Native.HTTRANSPARENT);

        // Screen physical px -> screen DIPs -> window-local DIPs.
        var screen = source.CompositionTarget.TransformFromDevice
            .Transform(new Point(x, y));
        var point = new Point(screen.X - Left, screen.Y - Top);

        var hit = VisualTreeHelper.HitTest(this, point);
        if (hit?.VisualHit is DependencyObject visual &&
            IsInteractive(visual))
        {
            return new IntPtr(Native.HTCLIENT);
        }

        return new IntPtr(Native.HTTRANSPARENT);
    }

    private static bool IsInteractive(DependencyObject? current)
    {
        while (current is not null && current is not Window)
        {
            if (current is FrameworkElement element)
            {
                if (element.Tag as string == "nexus") return true;
                if (element is ButtonBase or Slider or TextBox) return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }

    // ------------------------------------------------------------------
    // Positioning
    // ------------------------------------------------------------------

    /// <summary>Game mode toggling hook: re-evaluates visibility.</summary>
    public void SetGameMode(bool active) => UpdateVisibility();

    public void RefreshSettings()
    {
        UpdateContent();
        Reposition();
        UpdateVisibility();
    }

    private void UpdateContent()
    {
        if (PreviewMode)
        {
            ApplySnapshot(App.Media?.Current ?? new MediaSnapshot());
            return;
        }

        if (App.Media is not null)
            ApplySnapshot(App.Media.Current);
        else
            UpdateVisibility();
    }

    private void Maintain()
    {
        if (App.IsExiting) return;

        UpdateVisibility();

        var info = TaskbarService.GetInfo();
        if (info.Valid && (info.Left != _lastTaskbar.Left ||
                           info.Top != _lastTaskbar.Top ||
                           info.Right != _lastTaskbar.Right ||
                           info.Bottom != _lastTaskbar.Bottom ||
                           info.AutoHide != _lastTaskbar.AutoHide))
        {
            Reposition();
        }
    }

    private void Reposition()
    {
        var info = TaskbarService.GetInfo();
        _lastTaskbar = info;
        if (info.IsEmpty) return;

        var settings = App.Settings.Current.MiniPlayer;
        var taskbarHwnd = TaskbarService.FindTaskbar();
        double dpiScale = TaskbarService.GetScaleForHwnd(taskbarHwnd);
        int? trayLeft = TaskbarService.GetTrayLeft();

        var layout = TaskbarService.LayoutMiniPlayer(
            info, trayLeft,
            settings.OffsetX, settings.OffsetY,
            settings.Width, settings.Height,
            settings.CompactMode);

        if (layout is null)
        {
            LastHideReason = "недостаточно места на панели задач";
            Hide();
            return;
        }

        var value = layout.Value;

        // Layout is in physical pixels; WPF window units are DIPs.
        Left = value.X / dpiScale;
        Top = value.Y / dpiScale;
        Width = value.W / dpiScale;
        Height = value.H / dpiScale;

        _lastLayout = value;
    }

    private void UpdateVisibility()
    {
        if (_popup is { IsVisible: true }) return;

        var settings = App.Settings.Current.MiniPlayer;
        bool preview = PreviewMode;
        bool show = preview || (settings.Enabled && !App.GameModeActive);
        string reason = preview
            ? "предпросмотр тестового плеера"
            : "показано";

        var media = App.Media?.Current;

        if (!preview && show && settings.HideWhenNoMusic &&
            (media is null || !media.HasSession))
        {
            show = false;
            reason = "нет медиасессии («скрывать без музыки»)";
        }

        if (!preview && show && settings.HideAfterPauseSeconds > 0 &&
            media is { HasSession: true, IsPlaying: false })
        {
            _pausedSince ??= DateTime.UtcNow;
            if ((DateTime.UtcNow - _pausedSince.Value).TotalSeconds >=
                settings.HideAfterPauseSeconds)
            {
                show = false;
                reason = $"скрыт после паузы ({settings.HideAfterPauseSeconds} с)";
            }
        }
        else
        {
            _pausedSince = null;
        }

        if (!preview && show && Native.IsForegroundFullscreen())
        {
            show = false;
            reason = "полноэкранное приложение поверх панели задач";
        }

        if (show)
        {
            var info = TaskbarService.GetInfo();
            if (info.IsEmpty)
            {
                show = false;
                reason = "панель задач не найдена";
            }
            else if (TaskbarService.IsAutoHideHidden(info))
            {
                show = false;
                reason = "панель задач скрыта (auto-hide)";
            }
        }

        if (!settings.Enabled && !preview)
            reason = "мини-плеер выключен в настройках";
        else if (App.GameModeActive && !preview)
            reason = "режим игры";

        if (show && _lastLayout is null)
        {
            Reposition();
            show = _lastLayout is not null;
            if (!show) reason = "нет места на панели задач";
        }

        LastHideReason = reason;

        if (show && !IsVisible) Show();
        else if (!show && IsVisible) Hide();
    }

    // ------------------------------------------------------------------
    // Content
    // ------------------------------------------------------------------

    private void Attach()
    {
        if (_attached) return;
        _attached = true;

        if (App.Media is not null)
        {
            App.Media.MediaChanged += OnMedia;
            OnMedia(App.Media.Current);
        }
    }

    private void Detach()
    {
        if (!_attached) return;
        _attached = false;

        if (App.Media is not null)
            App.Media.MediaChanged -= OnMedia;
    }

    private void OnMedia(MediaSnapshot snapshot) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Normal,
            () => ApplySnapshot(snapshot));

    private MediaSnapshot? _lastSnapshot;

    private void ApplySnapshot(MediaSnapshot snapshot)
    {
        _lastSnapshot = snapshot;
        var settings = App.Settings.Current.MiniPlayer;

        // Режим предпросмотра: явно обозначенные условные данные,
        // кнопки кликабельны без реальной медиасессии.
        if (PreviewMode)
        {
            TitleText.Text = "Тестовый плеер";
            ArtistText.Text = "Предпросмотр — данные условные";

            ArtistText.Visibility = settings.ShowArtist
                ? Visibility.Visible : Visibility.Collapsed;
            CoverBox.Visibility = settings.ShowCover
                ? Visibility.Visible : Visibility.Collapsed;
            ButtonsPanel.Visibility = settings.ShowButtons
                ? Visibility.Visible : Visibility.Collapsed;

            TitleText.FontSize = settings.FontSize;
            ArtistText.FontSize = Math.Max(9, settings.FontSize - 2);
            CoverBox.Width = settings.CoverSize;
            CoverBox.Height = settings.CoverSize;

            PlayButton.Content = "▶";
            PrevButton.IsEnabled = true;
            PlayButton.IsEnabled = true;
            NextButton.IsEnabled = true;

            if (settings.ShowProgress)
            {
                ProgressFill.Width = Math.Max(0, 0.5 * ActualWidth);
                ProgressFill.Visibility = Visibility.Visible;
            }
            else
            {
                ProgressFill.Width = 0;
                ProgressFill.Visibility = Visibility.Collapsed;
            }

            _ = LoadCoverAsync(null);
            UpdateMarquee(settings);
            UpdateVisibility();
            return;
        }

        TitleText.Text = snapshot.HasSession
            ? snapshot.Title : "NEXUS";
        ArtistText.Text = snapshot.HasSession
            ? (string.IsNullOrWhiteSpace(snapshot.Artist)
                ? snapshot.AppName : snapshot.Artist)
            : "";

        ArtistText.Visibility =
            settings.ShowArtist && snapshot.HasSession
                ? Visibility.Visible : Visibility.Collapsed;

        CoverBox.Visibility = settings.ShowCover
            ? Visibility.Visible : Visibility.Collapsed;

        ButtonsPanel.Visibility = settings.ShowButtons
            ? Visibility.Visible : Visibility.Collapsed;

        TitleText.FontSize = settings.FontSize;
        ArtistText.FontSize = Math.Max(9, settings.FontSize - 2);

        CoverBox.Width = settings.CoverSize;
        CoverBox.Height = settings.CoverSize;

        PlayButton.Content = snapshot.IsPlaying ? "❚❚" : "▶";
        PrevButton.IsEnabled = snapshot.CanGoPrevious;
        NextButton.IsEnabled = snapshot.CanGoNext;
        PlayButton.IsEnabled = snapshot.CanTogglePlayPause;

        if (settings.ShowProgress && snapshot.TimelineSupported &&
            snapshot.Duration > TimeSpan.Zero)
        {
            double percent = snapshot.Position.TotalSeconds /
                             snapshot.Duration.TotalSeconds;
            ProgressFill.Width = Math.Max(0,
                Math.Min(1, percent) * ActualWidth);
            ProgressFill.Visibility = Visibility.Visible;
        }
        else
        {
            ProgressFill.Width = 0;
            ProgressFill.Visibility = Visibility.Collapsed;
        }

        _ = LoadCoverAsync(snapshot.CoverPath);
        UpdateMarquee(settings);
        UpdateVisibility();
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

    private void UpdateMarquee(MiniPlayerSettings settings)
    {
        _marquee?.Stop();
        _marquee = null;
        TitleText.RenderTransform = null;

        if (!settings.Marquee || !IsVisible) return;

        TitleText.Measure(new Size(double.PositiveInfinity,
            double.PositiveInfinity));
        double desired = TitleText.DesiredSize.Width;
        double available = TitleText.ActualWidth;

        if (desired <= available + 6 || desired <= 0) return;

        var transform = new TranslateTransform();
        TitleText.RenderTransform = transform;

        var animation = new DoubleAnimation
        {
            From = 0,
            To = -(desired - available),
            Duration = TimeSpan.FromSeconds(
                Math.Max(2, (desired - available) / 24.0)),
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever
        };

        _marquee = new Storyboard();
        _marquee.Children.Add(animation);
        Storyboard.SetTarget(animation, TitleText);
        Storyboard.SetTargetProperty(animation,
            new PropertyPath(
                "(UIElement.RenderTransform).(TranslateTransform.X)"));
        _marquee.Begin();
    }

    // ------------------------------------------------------------------
    // Interactions
    // ------------------------------------------------------------------

    private void OnCoverClick(object sender, MouseButtonEventArgs e)
    {
        OpenPlayerPopup();
        e.Handled = true;
    }

    private void OnTitleClick(object sender, MouseButtonEventArgs e)
    {
        _ = App.Media?.TogglePlayPauseAsync();
        e.Handled = true;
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

    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (App.Audio is null) return;

        float step = e.Delta > 0 ? 0.05f : -0.05f;
        App.Audio.SetVolume(App.Audio.Volume + step);
        e.Handled = true;
    }

    // ------------------------------------------------------------------
    // Expanded player popup
    // ------------------------------------------------------------------

    public void OpenPlayerPopup()
    {
        if (_popup is { IsVisible: true })
        {
            _popup.Activate();
            return;
        }

        _popup = new PlayerPopupWindow(this);
        _popup.Closed += (_, _) => _popup = null;
        _popup.Show();
        _popup.Activate();
    }

    public Point GetAnchor()
    {
        // Popup opens directly above the overlay, aligned to its cover.
        return new Point(Left, Top);
    }
}
