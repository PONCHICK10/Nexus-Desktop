using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using NexusDesktop.Interop;
using NexusDesktop.Models;
using NexusDesktop.Services;

namespace NexusDesktop.Widgets;

/// <summary>
/// A borderless desktop widget window: no taskbar button, no Alt+Tab
/// entry, optional click-through, edit-mode chrome with drag and resize.
/// </summary>
public sealed class WidgetWindow : Window
{
    private const double ShadowMargin = 6;
    private const double MinWidgetWidth = 100;
    private const double MinWidgetHeight = 70;

    private readonly WidgetManager _manager;
    private readonly Grid _root;
    private readonly Border _frame;
    private readonly ContentControl _host;
    private readonly ScaleTransform _scaleTransform;

    private readonly Border _chrome;
    private TextBlock _chromeTitle;

    private bool _dragging;
    private Point _dragStartCursor;
    private Point _dragStartPos;
    private bool _syncing;

    private readonly WidgetViewModelBase? _viewModel;

    public WidgetWindow(WidgetInstance instance, WidgetManager manager,
        UIElement view, string title)
    {
        Instance = instance;
        _manager = manager;
        _viewModel = (view as FrameworkElement)?.DataContext
            as WidgetViewModelBase;

        Title = $"NEXUS — {instance.Name}";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        Focusable = false;

        Left = instance.X;
        Top = instance.Y;
        Width = instance.Width;
        Height = instance.Height;
        Topmost = instance.Topmost;

        _scaleTransform = new ScaleTransform(instance.Scale, instance.Scale);

        _frame = new Border
        {
            CornerRadius = new CornerRadius(instance.CornerRadius),
            BorderThickness = new Thickness(instance.Border ? 1 : 0),
            BorderBrush = new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString("#33FFFFFF")),
            ClipToBounds = true
        };

        _host = new ContentControl
        {
            Content = view,
            LayoutTransform = _scaleTransform,
            Focusable = false
        };
        _frame.Child = _host;

        _root = new Grid
        {
            Margin = new Thickness(instance.Shadow ? ShadowMargin : 0)
        };
        _root.Children.Add(_frame);

        _chrome = BuildChrome(title);
        _root.Children.Add(_chrome);

        Content = _root;

        ApplyAppearance();

        SourceInitialized += (_, _) =>
        {
            ApplyWindowStyles();
            PlaceZOrder();
        };

        LocationChanged += (_, _) => SyncToInstance();
        SizeChanged += (_, _) => SyncToInstance();
    }

    public WidgetInstance Instance { get; }

    // ------------------------------------------------------------------
    // Chrome (edit mode)
    // ------------------------------------------------------------------

    private Border BuildChrome(string title)
    {
        var accent = new SolidColorBrush(ParseAccent());

        var chrome = new Border
        {
            Visibility = Visibility.Collapsed,
            BorderBrush = accent,
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(Instance.CornerRadius),
            Background = Brushes.Transparent,
            Cursor = Cursors.SizeAll,
            Margin = new Thickness(1)
        };

        chrome.MouseLeftButtonDown += OnDragStart;
        chrome.MouseMove += OnDragMove;
        chrome.MouseLeftButtonUp += OnDragEnd;

        var grid = new Grid();

        // Top action bar
        var bar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(4)
        };

        bar.Children.Add(ChromeButton("Настройки", IconSliders(),
            (_, _) => _manager.OpenSettings(Instance)));
        bar.Children.Add(ChromeButton("Дублировать", IconDuplicate(),
            (_, _) => _manager.Duplicate(Instance.Id)));
        bar.Children.Add(ChromeButton("Удалить", IconDelete(),
            (_, _) => _manager.Remove(Instance.Id)));

        var titleBlock = new TextBlock
        {
            Text = title,
            FontSize = 10,
            Foreground = new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString("#A5A5B0")),
            Margin = new Thickness(10, 8, 8, 8),
            VerticalAlignment = VerticalAlignment.Top
        };
        _chromeTitle = titleBlock;

        var topRow = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(bar, Dock.Right);
        topRow.Children.Add(bar);
        topRow.Children.Add(titleBlock);

        grid.Children.Add(topRow);

        // Resize handles (4 corners)
        grid.Children.Add(CornerThumb(HorizontalAlignment.Left,
            VerticalAlignment.Top, Cursors.SizeNWSE));
        grid.Children.Add(CornerThumb(HorizontalAlignment.Right,
            VerticalAlignment.Top, Cursors.SizeNESW));
        grid.Children.Add(CornerThumb(HorizontalAlignment.Left,
            VerticalAlignment.Bottom, Cursors.SizeNESW));
        grid.Children.Add(CornerThumb(HorizontalAlignment.Right,
            VerticalAlignment.Bottom, Cursors.SizeNWSE));

        chrome.Child = grid;
        return chrome;
    }

    private Button ChromeButton(string tooltip, UIElement icon,
        RoutedEventHandler onClick)
    {
        var button = new Button
        {
            Width = 24,
            Height = 24,
            Margin = new Thickness(2, 2, 0, 2),
            Background = new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString("#CC1B1B20")),
            BorderBrush = new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString("#33FFFFFF")),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            ToolTip = tooltip,
            Focusable = false
        };
        button.Click += onClick;

        var presenter = new ContentPresenter
        {
            Content = icon,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        button.Content = presenter;

        return button;
    }

    private static UIElement IconSliders() => new Path
    {
        Data = Geometry.Parse("M 2 5 H 22 M 2 12 H 22 M 2 19 H 22"),
        Stroke = Brushes.White,
        StrokeThickness = 1.6,
        Stretch = Stretch.Uniform,
        Width = 14,
        Height = 14,
        Margin = new Thickness(4)
    };

    private static UIElement IconDuplicate() => new Path
    {
        Data = Geometry.Parse("M 3 3 H 15 V 15 H 3 Z M 9 9 H 21 V 21 H 9 Z"),
        Stroke = Brushes.White,
        StrokeThickness = 1.6,
        Stretch = Stretch.Uniform,
        Width = 14,
        Height = 14,
        Margin = new Thickness(4)
    };

    private static UIElement IconDelete() => new Path
    {
        Data = Geometry.Parse(
            "M 4 6 H 20 M 9 6 V 3 H 15 V 6 M 7 6 L 8 21 H 16 L 17 6"),
        Stroke = Brushes.White,
        StrokeThickness = 1.6,
        Stretch = Stretch.Uniform,
        Width = 14,
        Height = 14,
        Margin = new Thickness(4)
    };

    private Thumb CornerThumb(HorizontalAlignment h, VerticalAlignment v,
        Cursor cursor)
    {
        var thumb = new Thumb
        {
            Width = 14,
            Height = 14,
            HorizontalAlignment = h,
            VerticalAlignment = v,
            Cursor = cursor,
            Margin = new Thickness(2),
            Background = Brushes.White,
            Opacity = 0.9
        };

        thumb.DragDelta += (_, e) =>
        {
            if (Instance.Locked) return;

            double dx = e.HorizontalChange;
            double dy = e.VerticalChange;

            if (h == HorizontalAlignment.Left)
            {
                var newWidth = Math.Max(MinWidgetWidth, Width - dx);
                var applied = Width - newWidth;
                Left += applied;
                Width = newWidth;
            }
            else
            {
                Width = Math.Max(MinWidgetWidth, Width + dx);
            }

            if (v == VerticalAlignment.Top)
            {
                var newHeight = Math.Max(MinWidgetHeight, Height - dy);
                var applied = Height - newHeight;
                Top += applied;
                Height = newHeight;
            }
            else
            {
                Height = Math.Max(MinWidgetHeight, Height + dy);
            }

            SyncToInstance();
        };

        thumb.DragCompleted += (_, _) => _manager.SaveLayout();
        return thumb;
    }

    // ------------------------------------------------------------------
    // Dragging
    // ------------------------------------------------------------------

    private void OnDragStart(object sender, MouseButtonEventArgs e)
    {
        if (!_manager.EditMode || Instance.Locked) return;

        // Do not start a drag from the chrome buttons.
        if (FindAncestor<Button>(e.OriginalSource as DependencyObject)
            is not null)
            return;

        _dragging = true;
        Native.GetCursorPos(out var startPoint);
        _dragStartCursor = new Point(startPoint.X, startPoint.Y);
        _dragStartPos = new Point(Left, Top);
        CaptureMouse();
        e.Handled = true;
    }

    private void OnDragMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;

        double dpi = PresentationSource.FromVisual(this)?.CompositionTarget
            ?.TransformFromDevice.M11 ?? 1.0;

        Native.GetCursorPos(out var current);
        double dx = (current.X - _dragStartCursor.X) / dpi;
        double dy = (current.Y - _dragStartCursor.Y) / dpi;

        double nx = _dragStartPos.X + dx;
        double ny = _dragStartPos.Y + dy;

        var grid = _manager.SnapGrid;
        if (grid > 0 && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            nx = GeometryHelper.Snap(nx, grid);
            ny = GeometryHelper.Snap(ny, grid);
        }

        Left = nx;
        Top = ny;
    }

    private void OnDragEnd(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;

        _dragging = false;
        ReleaseMouseCapture();
        _manager.SaveLayout();
        e.Handled = true;
    }

    private static T? FindAncestor<T>(DependencyObject? current)
        where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    // ------------------------------------------------------------------
    // Appearance / styles
    // ------------------------------------------------------------------

    public void ApplyAppearance()
    {
        if (_syncing) return;

        var instance = Instance;

        // Frame background
        if (instance.TransparentBackground)
        {
            _frame.Background = Brushes.Transparent;
        }
        else
        {
            try
            {
                var color = (Color)ColorConverter
                    .ConvertFromString(instance.BackgroundColor);
                color.A = (byte)Math.Clamp(
                    instance.BackgroundOpacity * color.A, 0, 255);
                _frame.Background = new SolidColorBrush(color);
            }
            catch
            {
                _frame.Background = new SolidColorBrush(
                    Color.FromArgb(230, 20, 20, 24));
            }
        }

        _frame.CornerRadius = new CornerRadius(instance.CornerRadius);
        _frame.BorderThickness = new Thickness(instance.Border ? 1 : 0);

        if (instance.Shadow)
        {
            _frame.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 18,
                ShadowDepth = 2,
                Opacity = 0.5
            };
            _root.Margin = new Thickness(ShadowMargin);
        }
        else
        {
            _frame.Effect = null;
            _root.Margin = new Thickness(0);
        }

        _scaleTransform.ScaleX = instance.Scale;
        _scaleTransform.ScaleY = instance.Scale;

        Topmost = instance.Topmost;

        ApplyWindowStyles();
        UpdateChrome();
    }

    private void ApplyWindowStyles()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        // Widgets never show up in Alt+Tab or on the taskbar.
        Native.AddExStyle(hwnd, Native.WS_EX_TOOLWINDOW);

        if (Instance.ClickThrough && !_manager.EditMode)
            Native.AddExStyle(hwnd, Native.WS_EX_TRANSPARENT);
        else
            Native.RemoveExStyle(hwnd, Native.WS_EX_TRANSPARENT);
    }

    public void PlaceZOrder()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        if (Instance.Topmost)
        {
            Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }
        else
        {
            Native.PlaceAboveDesktop(hwnd);
        }
    }

    public void UpdateChrome()
    {
        _chrome.Visibility =
            _manager.EditMode ? Visibility.Visible : Visibility.Collapsed;

        if (_manager.EditMode && Instance.Locked)
            _chrome.BorderBrush = new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString("#FF493F"));
        else
            _chrome.BorderBrush = new SolidColorBrush(ParseAccent());

        ApplyWindowStyles();
    }

    /// <summary>Lets the widget view refresh after settings changed.</summary>
    public void NotifyOptionsChanged() => _viewModel?.NotifyOptionsChanged();

    public void UpdateFromInstance()
    {
        _syncing = true;
        try
        {
            Left = Instance.X;
            Top = Instance.Y;
            Width = Instance.Width;
            Height = Instance.Height;
            ApplyAppearance();
        }
        finally
        {
            _syncing = false;
        }
    }

    private void SyncToInstance()
    {
        if (_syncing) return;

        Instance.X = Left;
        Instance.Y = Top;
        Instance.Width = Width;
        Instance.Height = Height;
    }

    private Color ParseAccent()
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(Instance.AccentColor);
        }
        catch
        {
            return Color.FromRgb(0xFF, 0x28, 0x1B);
        }
    }

    public void SavePosition()
    {
        SyncToInstance();
        _manager.SaveLayout();
    }
}
