using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NexusDesktop.Models;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Views;

public partial class HotkeysView : UserControl
{
    public HotkeysView()
    {
        InitializeComponent();
        Loaded += (_, _) => (DataContext as HotkeysViewModel)?.Attach();
        Unloaded += (_, _) => (DataContext as HotkeysViewModel)?.Detach();
    }

    private void OnCaptureKey(object sender, KeyEventArgs e)
    {
        if (DataContext is not HotkeysViewModel vm) return;
        if ((sender as FrameworkElement)?.DataContext
            is not HotkeyItemViewModel item)
            return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        // Ignore modifier-only presses.
        if (key is Key.LeftCtrl or Key.RightCtrl
            or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin
            or Key.None)
        {
            e.Handled = true;
            return;
        }

        int modifiers = 0;
        var pressed = Keyboard.Modifiers;

        if (pressed.HasFlag(ModifierKeys.Control))
            modifiers |= HotkeyParser.ModControl;
        if (pressed.HasFlag(ModifierKeys.Alt))
            modifiers |= HotkeyParser.ModAlt;
        if (pressed.HasFlag(ModifierKeys.Shift))
            modifiers |= HotkeyParser.ModShift;
        if (pressed.HasFlag(ModifierKeys.Windows))
            modifiers |= HotkeyParser.ModWin;

        int vk = KeyInterop.VirtualKeyFromKey(key);
        item.Binding = HotkeyParser.Format(modifiers, vk);

        e.Handled = true;
    }
}
