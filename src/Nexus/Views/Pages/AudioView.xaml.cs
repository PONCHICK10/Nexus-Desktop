using System.Windows;
using System.Windows.Controls;
using NexusDesktop.Models;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Views;

public partial class AudioView : UserControl
{
    public AudioView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as AudioViewModel)?.Attach();
        Unloaded += (_, _) => (DataContext as AudioViewModel)?.Detach();
    }

    private static AudioDeviceModel? Device(object sender) =>
        (sender as FrameworkElement)?.DataContext as AudioDeviceModel;

    private void OnAssignA(object sender, RoutedEventArgs e)
    {
        if (Device(sender) is { } device)
            (DataContext as AudioViewModel)?.AssignA(device);
    }

    private void OnAssignB(object sender, RoutedEventArgs e)
    {
        if (Device(sender) is { } device)
            (DataContext as AudioViewModel)?.AssignB(device);
    }

    private void OnSelectDevice(object sender, RoutedEventArgs e)
    {
        if (Device(sender) is { } device)
            (DataContext as AudioViewModel)?.SwitchTo(device);
    }

    private void OnToggleMute(object sender, RoutedEventArgs e) =>
        App.Audio?.ToggleMute();
}
