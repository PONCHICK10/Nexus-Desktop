using System.Windows.Controls;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Views;

public partial class AboutView : UserControl
{
    public AboutView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as AboutViewModel)?.Attach();
        Unloaded += (_, _) => (DataContext as AboutViewModel)?.Detach();
    }
}
