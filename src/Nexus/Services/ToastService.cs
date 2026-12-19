using System;
using System.Windows;
using System.Windows.Threading;
using NexusDesktop.Views;

namespace NexusDesktop.Services;

/// <summary>Shows short-lived toast notifications above the taskbar.</summary>
public sealed class ToastService
{
    private readonly Dispatcher _dispatcher;
    private ToastWindow? _window;

    public ToastService()
    {
        _dispatcher = Application.Current.Dispatcher;
    }

    public void Show(string title, string text)
    {
        try
        {
            if (App.Settings is null) return;
            if (!App.Settings.Current.ToastNotifications) return;

            _dispatcher.BeginInvoke(DispatcherPriority.Normal, () =>
            {
                try
                {
                    _window ??= new ToastWindow();
                    _window.SetContent(title, text);
                    _window.Show();
                }
                catch { }
            });
        }
        catch { }
    }
}
