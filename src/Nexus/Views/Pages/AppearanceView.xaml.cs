using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Views;

public partial class AppearanceView : UserControl
{
    public AppearanceView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as AppearanceViewModel)?.Attach();
        Unloaded += (_, _) => (DataContext as AppearanceViewModel)?.Detach();
    }

    private void OnThemeClick(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ThemeOption theme &&
            DataContext is AppearanceViewModel vm)
        {
            vm.SelectedTheme = theme.Id;
        }
    }
}
