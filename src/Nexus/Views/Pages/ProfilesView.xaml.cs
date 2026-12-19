using System.Windows;
using System.Windows.Controls;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Views;

public partial class ProfilesView : UserControl
{
    public ProfilesView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as ProfilesViewModel)?.Attach();
        Unloaded += (_, _) => (DataContext as ProfilesViewModel)?.Detach();
    }

    private static string? ItemKey(object sender) =>
        (sender as FrameworkElement)?.DataContext as string;

    private ProfilesViewModel? Vm => DataContext as ProfilesViewModel;

    private void OnApply(object sender, RoutedEventArgs e)
    {
        if (ItemKey(sender) is { } name)
            Vm?.ApplyProfile(name);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (ItemKey(sender) is { } name)
            Vm?.SaveTo(name);
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (ItemKey(sender) is { } name)
            Vm?.DeleteProfile(name);
    }
}
