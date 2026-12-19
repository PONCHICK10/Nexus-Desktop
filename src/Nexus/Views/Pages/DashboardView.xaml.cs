using System.Windows.Controls;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Views;

public partial class DashboardView : UserControl
{
    public DashboardView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as DashboardViewModel)?.Attach();
        Unloaded += (_, _) => (DataContext as DashboardViewModel)?.Detach();
    }
}
