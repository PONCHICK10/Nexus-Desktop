using System.Windows.Controls;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Views;

public partial class WallpapersView : UserControl
{
    public WallpapersView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as WallpapersViewModel)?.Attach();
        Unloaded += (_, _) => (DataContext as WallpapersViewModel)?.Detach();
    }
}
