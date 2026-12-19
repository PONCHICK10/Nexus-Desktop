using System.Windows;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Views;

public partial class DiagnosticsWindow : Window
{
    public DiagnosticsWindow()
    {
        InitializeComponent();
        DataContext = new DiagnosticsViewModel();

        Closed += (_, _) =>
            (DataContext as DiagnosticsViewModel)?.Detach();
    }
}
