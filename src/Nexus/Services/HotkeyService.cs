using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using NexusDesktop.Interop;
using NexusDesktop.Models;

namespace NexusDesktop.Services;

/// <summary>Статус регистрации одного горячего сочетания.</summary>
/// <param name="State">registered | conflict | error | parse_error | not_registered</param>
public sealed record HotkeyRegistrationStatus(
    string ActionId,
    string Binding,
    string State,
    int Win32Error)
{
    public bool IsRegistered => State == "registered";

    public string StateText => State switch
    {
        "registered" => "Зарегистрирована",
        "conflict" => "Конфликт — занята другим приложением",
        "parse_error" => "Некорректное сочетание",
        "error" => $"Ошибка регистрации (код {Win32Error})",
        _ => "Не зарегистрирована"
    };
}

/// <summary>
/// Global hotkeys registered through the standard Win32 RegisterHotKey API.
/// Conflicts with other applications are reported instead of swallowed.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    /// <summary>ERROR_HOTKEY_ALREADY_REGISTERED.</summary>
    public const int ErrorHotkeyAlreadyRegistered = 1409;

    private readonly Dictionary<int, string> _byId = new();
    private readonly Dictionary<string, HotkeyRegistrationStatus> _statuses =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly List<HotkeyRegistrationStatus> _ordered = new();
    private HwndSource? _source;
    private bool _disposed;

    /// <summary>action id (edit, audio, ...)</summary>
    public event Action<string>? HotkeyPressed;

    /// <summary>Fired when a binding could not be registered.</summary>
    public event Action<string, string>? HotkeyFailed;

    /// <summary>Статусы всех сочетаний (для диагностики).</summary>
    public IReadOnlyList<HotkeyRegistrationStatus> Statuses => _ordered;

    public HotkeyRegistrationStatus? GetStatus(string actionId)
    {
        _statuses.TryGetValue(actionId, out var status);
        return status;
    }

    /// <summary>
    /// Ленивая инициализация: создаёт скрытое окно (message-only) и хук.
    /// Раньше Initialize() нигде не вызывался, из-за чего RegisterAll
    /// молча выходил и ни одно сочетание не регистрировалось.
    /// </summary>
    private bool EnsureInitialized()
    {
        if (_source is not null) return true;
        if (_disposed) return false;

        try
        {
            var parameters = new HwndSourceParameters("NexusHotkeys")
            {
                WindowStyle = 0,
                ParentWindow = new IntPtr(-3) // HWND_MESSAGE
            };

            _source = new HwndSource(parameters);
            _source.AddHook(WndProc);
            DiagnosticLog.Info("Hotkeys",
                "Скрытое окно хоткеев создано");
            return true;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Error("Hotkeys",
                "Не удалось создать окно для горячих клавиш", ex);
            _source = null;
            return false;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam,
        IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (_byId.TryGetValue(id, out var action))
            {
                DiagnosticLog.Info("Hotkeys", $"WM_HOTKEY: {action}");
                HotkeyPressed?.Invoke(action);
                handled = true;
            }
        }

        return IntPtr.Zero;
    }

    /// <summary>(Re)registers every configured hotkey.</summary>
    public void RegisterAll(HotkeySettings settings)
    {
        if (settings is null) return;
        if (!EnsureInitialized()) return;

        UnregisterAll();

        foreach (var (actionId, title, binding) in settings.All())
        {
            if (!HotkeyParser.TryParse(binding, out int modifiers, out int vk))
            {
                SetStatus(actionId, binding, "parse_error", 0);
                DiagnosticLog.Warn("Hotkeys",
                    $"{actionId}: некорректное сочетание «{binding}»");
                HotkeyFailed?.Invoke(actionId, binding);
                continue;
            }

            int id = NextId();
            uint mods = (uint)(modifiers | HotkeyParser.ModNoRepeat);

            if (Native.RegisterHotKey(_source!.Handle, id, mods, (uint)vk))
            {
                _byId[id] = actionId;
                SetStatus(actionId, binding, "registered", 0);
                DiagnosticLog.Info("Hotkeys",
                    $"{actionId}: зарегистрирована {binding} (id={id})");
            }
            else
            {
                int code = Marshal.GetLastWin32Error();
                var state = code == ErrorHotkeyAlreadyRegistered
                    ? "conflict"
                    : "error";
                SetStatus(actionId, binding, state, code);
                DiagnosticLog.Warn("Hotkeys",
                    $"{actionId}: не удалось зарегистрировать «{binding}» " +
                    $"(код {code}{(state == "conflict" ? ", конфликт" : "")})");
                HotkeyFailed?.Invoke(actionId, binding);
            }
        }
    }

    private int NextId()
    {
        var id = 100;
        while (_byId.ContainsKey(id)) id++;
        return id;
    }

    private void SetStatus(string actionId, string binding, string state,
        int code)
    {
        var status = new HotkeyRegistrationStatus(actionId, binding, state, code);
        _statuses[actionId] = status;

        var idx = _ordered.FindIndex(s =>
            string.Equals(s.ActionId, actionId,
                StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) _ordered[idx] = status;
        else _ordered.Add(status);
    }

    public void UnregisterAll()
    {
        if (_source is null) return;

        foreach (var id in _byId.Keys)
        {
            if (!Native.UnregisterHotKey(_source.Handle, id))
            {
                DiagnosticLog.Warn("Hotkeys",
                    $"UnregisterHotKey({id}) не удался, код " +
                    Marshal.GetLastWin32Error());
            }
        }

        _byId.Clear();

        // Все сочетания теперь не зарегистрированы (статусы обновятся
        // при следующем RegisterAll).
        for (var i = 0; i < _ordered.Count; i++)
        {
            var s = _ordered[i];
            if (s.State == "registered")
                _ordered[i] = s with { State = "not_registered", Win32Error = 0 };
        }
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
