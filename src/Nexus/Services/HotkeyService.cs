using System;
using System.Collections.Generic;
using System.Windows.Interop;
using NexusDesktop.Interop;
using NexusDesktop.Models;

namespace NexusDesktop.Services;

/// <summary>
/// Global hotkeys registered through the standard Win32 RegisterHotKey API.
/// Conflicts with other applications are reported instead of swallowed.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private readonly Dictionary<int, string> _byId = new();
    private HwndSource? _source;
    private bool _disposed;

    /// <summary>action id (edit, audio, ...)</summary>
    public event Action<string>? HotkeyPressed;

    /// <summary>Fired when a binding could not be registered.</summary>
    public event Action<string, string>? HotkeyFailed;

    public void Initialize()
    {
        if (_source is not null) return;

        var parameters = new HwndSourceParameters("NexusHotkeys")
        {
            WindowStyle = 0,
            ParentWindow = new IntPtr(-3) // HWND_MESSAGE
        };

        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam,
        IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (_byId.TryGetValue(id, out var action))
            {
                HotkeyPressed?.Invoke(action);
                handled = true;
            }
        }

        return IntPtr.Zero;
    }

    /// <summary>(Re)registers every configured hotkey.</summary>
    public void RegisterAll(HotkeySettings settings)
    {
        if (_source is null) return;

        UnregisterAll();

        foreach (var (actionId, _title, binding) in settings.All())
        {
            if (!HotkeyParser.TryParse(binding, out int modifiers, out int vk))
            {
                HotkeyFailed?.Invoke(actionId, binding);
                continue;
            }

            int id = _byId.Count + 100;
            uint mods = (uint)(modifiers | HotkeyParser.ModNoRepeat);

            if (Native.RegisterHotKey(_source.Handle, id, mods, (uint)vk))
            {
                _byId[id] = actionId;
            }
            else
            {
                HotkeyFailed?.Invoke(actionId, binding);
            }
        }
    }

    public void UnregisterAll()
    {
        if (_source is null) return;

        foreach (var id in _byId.Keys)
            Native.UnregisterHotKey(_source.Handle, id);

        _byId.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        UnregisterAll();

        if (_source is not null)
        {
            _source.RemoveHook(WndProc);
            _source.Dispose();
            _source = null;
        }
    }
}
