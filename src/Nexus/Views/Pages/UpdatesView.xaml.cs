using System.Windows.Controls;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Views;

public partial class UpdatesView : UserControl
{
    public UpdatesView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as UpdatesViewModel)?.Attach();
        Unloaded += (_, _) => (DataContext as UpdatesViewModel)?.Detach();
    }
}
