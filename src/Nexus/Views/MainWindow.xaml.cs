using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Views;

public partial class MainWindow : Window
{
    private MainViewModel? _viewModel;
    private readonly System.Collections.Generic.Dictionary<string, ToggleButton>
        _navButtons = new();

    public MainWindow()
    {
        InitializeComponent();

        VersionLabel.Text = $"v{App.VersionText.ToUpperInvariant()}";

        ApplyPlacement();
        BindViewModel(App.MainVm);

        Loaded += (_, _) =>
        {
            // Re-place widgets after the shell is fully ready.
            App.Widgets?.RepositionAll();
        };
    }

    public void BindViewModel(MainViewModel viewModel)
    {
        if (_viewModel is not null)
            _viewModel.PageChanged -= OnPageChanged;

        _viewModel = viewModel;
        DataContext = viewModel;

        BuildSidebar(viewModel);
        _viewModel.PageChanged += OnPageChanged;

        OnPageChanged(_viewModel.CurrentPageId);
    }

    // ------------------------------------------------------------------
    // Sidebar navigation
    // ------------------------------------------------------------------

    private void BuildSidebar(MainViewModel viewModel)
    {
        NavHost.Children.Clear();
        _navButtons.Clear();

        foreach (var group in viewModel.Groups)
        {
            var header = new TextBlock
            {
                Text = group.Title,
                Style = (Style)FindResource("Nav.Group")
            };
            NavHost.Children.Add(header);

            foreach (var item in group.Items)
            {
                var button = new ToggleButton
                {
                    Content = new TextBlock
                    {
                        Text = item.Title,
                        VerticalAlignment = VerticalAlignment.Center
                    },
                    Tag = BuildIcon(item.IconPath),
                    Style = (Style)FindResource("Nav.Item"),
                    ToolTip = item.Subtitle,
                    IsChecked = item.Id == viewModel.CurrentPageId
                };

                var id = item.Id;
                button.Checked += (_, _) =>
                {
                    if (button.IsChecked == true)
                        viewModel.Select(id);
                };

                _navButtons[id] = button;
                NavHost.Children.Add(button);
            }
        }
    }

    private static Path BuildIcon(string data)
    {
        Geometry geometry;
        try
        {
            geometry = Geometry.Parse(data);
        }
        catch
        {
            geometry = RectangleGeometrys();
        }

        return new Path
        {
            Data = geometry,
            Stretch = Stretch.Uniform,
            Width = 16,
            Height = 16,
            StrokeThickness = 1.6,
            Stroke = new SolidColorBrush(
                Color.FromRgb(0xA5, 0xA5, 0xB0)),
            Fill = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static Geometry RectangleGeometrys() =>
        new RectangleGeometry(new Rect(0, 0, 16, 16));

    private void OnPageChanged(string pageId)
    {
        foreach (var (id, button) in _navButtons)
            button.IsChecked = id == pageId;

        if (_viewModel?.CurrentPage is null) return;

        PageHost.Content = _viewModel.CurrentPage;

        var animation = new DoubleAnimation
        {
            From = 0.35,
            To = 1.0,
            Duration = TimeSpan.FromMilliseconds(180)
        };
        PageHost.BeginAnimation(OpacityProperty, animation);
    }

    // ------------------------------------------------------------------
    // Window controls
    // ------------------------------------------------------------------

    private void OnMinimize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;

    private void OnClose(object sender, RoutedEventArgs e) =>
        CloseToTray();

    private void CloseToTray()
    {
        if (App.IsExiting)
        {
            Close();
            return;
        }

        SavePlacement();
        Hide();
    }

    public void ShowMain()
    {
        Show();

        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;

        Activate();
        Topmost = true;
        Topmost = false;
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);

        if (MaximizeIcon is not null)
        {
            MaximizeIcon.Data = WindowState == WindowState.Maximized
                ? Geometry.Parse("M 0 2 H 8 V 10 H 0 Z M 2 0 H 10 V 8 H 8")
                : Geometry.Parse("M 0 0 H 10 V 10 H 0 Z");
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!App.IsExiting)
        {
            e.Cancel = true;
            CloseToTray();
            return;
        }

        SavePlacement();
        base.OnClosing(e);
    }

    // ------------------------------------------------------------------
    // Placement persistence
    // ------------------------------------------------------------------

    private void ApplyPlacement()
    {
        var placement = App.Settings?.Current.MainWindow;
        if (placement is null) return;

        if (placement.HasPosition)
        {
            Left = placement.X;
            Top = placement.Y;
            WindowStartupLocation = WindowStartupLocation.Manual;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        if (placement.Width >= 640) Width = placement.Width;
        if (placement.Height >= 480) Height = placement.Height;

        if (placement.Maximized)
            WindowState = WindowState.Maximized;
    }

    private void SavePlacement()
    {
        if (App.Settings is null) return;

        var placement = App.Settings.Current.MainWindow;

        if (WindowState == WindowState.Normal)
        {
            placement.X = Left;
            placement.Y = Top;
            placement.Width = Width;
            placement.Height = Height;
            placement.Maximized = false;
        }
        else
        {
            placement.Maximized = true;
        }

        App.Settings.Save();
    }
}
