using System;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NexusDesktop.Interop;

namespace NexusDesktop.Views;

public partial class ToastWindow : Window
{
    private readonly DispatcherTimer _hideTimer;

    public ToastWindow()
    {
        InitializeComponent();

        _hideTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2.8)
        };
        _hideTimer.Tick += (_, _) => HideAnimated();

        SourceInitialized += (_, _) =>
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this)
                .Handle;
            Native.AddExStyle(hwnd, Native.WS_EX_TOOLWINDOW);
            Native.AddExStyle(hwnd, Native.WS_EX_NOACTIVATE);
        };

        Loaded += (_, _) =>
        {
            PositionNearTaskbar();
            Opacity = 0;
            var show = new DoubleAnimation
            {
                From = 0,
                To = 1,
                Duration = TimeSpan.FromMilliseconds(160)
            };
            BeginAnimation(OpacityProperty, show);
            _hideTimer.Stop();
            _hideTimer.Start();
        };
    }

    public void SetContent(string title, string body)
    {
        TitleText.Text = title;
        BodyText.Text = body;
        BodyText.Visibility = string.IsNullOrEmpty(body)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void PositionNearTaskbar()
    {
        var info = Services.TaskbarService.GetInfo();
        double margin = 16;

        if (info.Valid)
        {
            double dpi = Services.TaskbarService.GetScaleForHwnd(
                Services.TaskbarService.FindTaskbar());
            Left = (info.Right - Width - margin) / dpi;
            Top = (info.Top - Height - margin) / dpi;
        }
        else
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - Width - margin;
            Top = area.Bottom - Height - margin;
        }
    }

    private void HideAnimated()
    {
        _hideTimer.Stop();

        var hide = new DoubleAnimation
        {
            From = Opacity,
            To = 0,
            Duration = TimeSpan.FromMilliseconds(180)
        };
        hide.Completed += (_, _) => Hide();
        BeginAnimation(OpacityProperty, hide);
    }
}
