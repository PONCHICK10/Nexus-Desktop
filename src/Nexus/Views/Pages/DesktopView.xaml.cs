using System.Windows;
using System.Windows.Controls;
using NexusDesktop.Models;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Views;

public partial class DesktopView : UserControl
{
    public DesktopView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as DesktopViewModel)?.Attach();
        Unloaded += (_, _) => (DataContext as DesktopViewModel)?.Detach();
    }

    private static WidgetInstance? Instance(object sender) =>
        (sender as FrameworkElement)?.DataContext as WidgetInstance;

    private void OnToggleWidget(object sender, RoutedEventArgs e)
    {
        if (Instance(sender) is { } widget)
            App.Widgets?.SetWidgetVisible(widget, !widget.Visible);
    }

    private void OnWidgetSettings(object sender, RoutedEventArgs e)
    {
        if (Instance(sender) is { } widget)
            App.Widgets?.OpenSettings(widget);
    }

    private void OnWidgetDuplicate(object sender, RoutedEventArgs e)
    {
        if (Instance(sender) is { } widget)
            App.Widgets?.Duplicate(widget.Id);
    }

    private void OnWidgetDelete(object sender, RoutedEventArgs e)
    {
        if (Instance(sender) is { } widget)
            App.Widgets?.Remove(widget.Id);
    }
}
