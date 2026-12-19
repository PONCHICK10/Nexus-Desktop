using System.Windows.Controls;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Views;

public partial class DiagnosticsView : UserControl
{
    public DiagnosticsView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as DiagnosticsViewModel)?.Attach();
        Unloaded += (_, _) => (DataContext as DiagnosticsViewModel)?.Detach();
    }
}
