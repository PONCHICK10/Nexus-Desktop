using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NexusDesktop.Models;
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

    // ------------------------------------------------------------------
    // П5: плашки цветов → графический ColorPicker
    // ------------------------------------------------------------------

    private void OnSwatchClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not string prop)
            return;
        if (DataContext is not AppearanceViewModel vm)
            return;

        string current = GetColor(vm, prop);
        string fallback = GetFactoryDefault(prop);

        var picker = new ColorPickerWindow(current, fallback,
            livePreview: value => SetColor(vm, prop, value))
        {
            Owner = Window.GetWindow(this)
        };

        bool? accepted = picker.ShowDialog();
        if (accepted == true)
            SetColor(vm, prop, picker.ResultHex);
        else
            SetColor(vm, prop, current); // Отмена: возвращаем прежний цвет.
    }

    private static string GetColor(AppearanceViewModel vm, string prop) =>
        prop switch
        {
            "WindowBackground" => vm.WindowBackground,
            "SidebarColor" => vm.SidebarColor,
            "CardColor" => vm.CardColor,
            "CardHoverColor" => vm.CardHoverColor,
            "Accent" => vm.Accent,
            "Accent2" => vm.Accent2,
            "TextColor" => vm.TextColor,
            "TextSecondaryColor" => vm.TextSecondaryColor,
            _ => "#FFFFFFFF"
        };

    private static void SetColor(AppearanceViewModel vm, string prop,
        string value)
    {
        switch (prop)
        {
            case "WindowBackground": vm.WindowBackground = value; break;
            case "SidebarColor": vm.SidebarColor = value; break;
            case "CardColor": vm.CardColor = value; break;
            case "CardHoverColor": vm.CardHoverColor = value; break;
            case "Accent": vm.Accent = value; break;
            case "Accent2": vm.Accent2 = value; break;
            case "TextColor": vm.TextColor = value; break;
            case "TextSecondaryColor": vm.TextSecondaryColor = value; break;
        }
    }

    /// <summary>Заводское значение параметра (для кнопки «По умолчанию»).</summary>
    private static string GetFactoryDefault(string prop)
    {
        var defaults = new ThemeSettings();
        return prop switch
        {
            "WindowBackground" => defaults.WindowBackground,
            "SidebarColor" => defaults.Sidebar,
            "CardColor" => defaults.Card,
            "CardHoverColor" => defaults.CardHover,
            "Accent" => defaults.Accent,
            "Accent2" => defaults.Accent2,
            "TextColor" => defaults.Text,
            "TextSecondaryColor" => defaults.TextSecondary,
            _ => "#FFFFFFFF"
        };
    }
}
