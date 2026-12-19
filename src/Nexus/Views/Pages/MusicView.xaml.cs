using System;
using System.Windows;
using System.Windows.Controls;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Views;

public partial class MusicView : UserControl
{
    public MusicView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as MusicViewModel)?.Attach();
        Unloaded += (_, _) => (DataContext as MusicViewModel)?.Detach();
    }

    private void OnSeek(object sender,
        RoutedPropertyChangedEventArgs<double> e)
    {
        if (DataContext is not MusicViewModel vm) return;

        // Ignore updates pushed from the view-model (progress sync).
        if (Math.Abs(e.NewValue - vm.Progress) < 0.05) return;

        var duration = App.Media?.Current.Duration ?? TimeSpan.Zero;
        if (duration <= TimeSpan.Zero) return;

        vm.Seek.Execute(e.NewValue);
    }

    private void OnSwitchA(object sender, RoutedEventArgs e) =>
        (DataContext as MusicViewModel)?.SwitchA();

    private void OnSwitchB(object sender, RoutedEventArgs e) =>
        (DataContext as MusicViewModel)?.SwitchB();
}
