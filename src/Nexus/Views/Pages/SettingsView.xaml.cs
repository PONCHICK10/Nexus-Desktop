using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as SettingsViewModel)?.Attach();
        Unloaded += (_, _) => (DataContext as SettingsViewModel)?.Detach();
    }

    private SettingsViewModel? Vm => DataContext as SettingsViewModel;

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "Резервная копия NEXUS (*.nexus)|*.nexus",
            FileName = "Nexus-Backup.nexus"
        };

        if (dialog.ShowDialog() != true || Vm is null) return;

        BackupStatus.Text = Vm.Export(dialog.FileName);
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Резервная копия NEXUS (*.nexus)|*.nexus"
        };

        if (dialog.ShowDialog() != true || Vm is null) return;

        BackupStatus.Text = Vm.Import(dialog.FileName);
    }
}
