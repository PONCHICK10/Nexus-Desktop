using System.Windows;
using System.Windows.Controls;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Views;

public partial class TaskbarView : UserControl
{
    public TaskbarView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as TaskbarViewModel)?.Attach();
        Unloaded += (_, _) => (DataContext as TaskbarViewModel)?.Detach();
    }

    private void OnOpenAudio(object sender, RoutedEventArgs e) =>
        App.Navigate("audio");
}
