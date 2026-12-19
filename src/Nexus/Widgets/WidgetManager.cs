using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using NexusDesktop.Models;
using NexusDesktop.Services;

namespace NexusDesktop.Widgets;

/// <summary>
/// Owns every widget window: creation, removal, duplication, edit mode,
/// visibility and layout persistence.
/// </summary>
public sealed class WidgetManager : IDisposable
{
    private readonly Dictionary<string, WidgetWindow> _windows = new();
    private readonly SettingsService _settings;
    private bool _disposed;

    public WidgetManager(SettingsService settings)
    {
        _settings = settings;
        EditMode = settings.Current.EditMode;
        WidgetsVisible = settings.Current.WidgetsVisible;
    }

    public bool EditMode { get; private set; }
    public bool WidgetsVisible { get; private set; }
    public double SnapGrid => _settings.Current.SnapGrid;

    public event Action? EditModeChanged;
    public event Action? WidgetsChanged;
    public event Action<WidgetInstance>? SettingsRequested;

    public IReadOnlyList<WidgetWindow> Windows => _windows.Values.ToList();

    public int ActiveCount =>
        _windows.Values.Count(w => w.Instance.Visible && w.IsVisible);

    // ------------------------------------------------------------------
    // Creation
    // ------------------------------------------------------------------

    public void LoadFromSettings()
    {
        foreach (var instance in _settings.Current.Widgets.ToList())
        {
            if (instance.Disabled)
            {
                DiagnosticLog.Info("Widgets",
                    $"Виджет '{instance.Name}' отключён — пропуск");
                continue;
            }

            try
            {
                CreateWindow(instance);
            }
            catch (Exception ex)
            {
                // Один сломанный виджет не должен ронять остальные.
                StartupTracker.WidgetFailed(instance.Id, instance.Name,
                    ex.Message);
                DiagnosticLog.Error("Widgets",
                    $"Создание виджета '{instance.Name}'", ex);
            }
        }

        WidgetsChanged?.Invoke();
    }

    private WidgetWindow? CreateWindow(WidgetInstance instance)
    {
        if (_windows.ContainsKey(instance.Id)) return _windows[instance.Id];

        var descriptor = WidgetRegistry.Find(instance.Type);
        if (descriptor is null)
        {
            StartupTracker.WidgetFailed(instance.Id, instance.Type,
                "неизвестный тип виджета");
            return null;
        }

        StartupTracker.WidgetStarting(instance.Id, descriptor.Title);

        UIElement view;
        try
        {
            view = descriptor.CreateView(instance);
        }
        catch (Exception ex)
        {
            StartupTracker.WidgetFailed(instance.Id, descriptor.Title,
                ex.Message);
            DiagnosticLog.Error("Widgets",
                $"Создание представления '{descriptor.Title}'", ex);
            return null;
        }

        try
        {
            var window = new WidgetWindow(instance, this, view, descriptor.Title);
            _windows[instance.Id] = window;

            if (instance.Visible && WidgetsVisible)
                window.Show();

            return window;
        }
        catch (Exception ex)
        {
            StartupTracker.WidgetFailed(instance.Id, descriptor.Title,
                ex.Message);
            DiagnosticLog.Error("Widgets",
                $"Создание окна '{descriptor.Title}'", ex);
            return null;
        }
    }

    /// <summary>
    /// Отключить виджет из диагностики/восстановления: остаётся в
    /// настройках (Disabled), окно закрывается.
    /// </summary>
    public void DisableInstance(string id)
    {
        var instance = _settings.Current.Widgets
            .FirstOrDefault(w => w.Id == id);
        if (instance is null) return;

        instance.Disabled = true;

        // Важно: не Remove() — он удаляет запись из настройок.
        if (_windows.TryGetValue(id, out var window))
        {
            _windows.Remove(id);
            window.Close();
        }

        _settings.SaveNow();
        DiagnosticLog.Warn("Widgets",
            $"Виджет '{instance.Name}' отключён");
        WidgetsChanged?.Invoke();
    }

    public WidgetWindow Add(string type)
    {
        var descriptor = WidgetRegistry.Find(type);
        if (descriptor is null)
            throw new ArgumentException($"Unknown widget type: {type}");

        var instance = new WidgetInstance
        {
            Type = type,
            Name = descriptor.Title,
            Width = descriptor.DefaultWidth,
            Height = descriptor.DefaultHeight,
            ClickThrough = descriptor.ClickThrough
        };

        // Place the new widget in the top-left free area of the work area.
        var work = SystemParameters.WorkArea;
        instance.X = work.Left + 40 + (_settings.Current.Widgets.Count % 5) * 24;
        instance.Y = work.Top + 40 + (_settings.Current.Widgets.Count % 5) * 24;

        _settings.Current.Widgets.Add(instance);
        var window = CreateWindow(instance);

        WidgetsChanged?.Invoke();
        SaveLayout();

        return window!;
    }

    public void Remove(string id)
    {
        if (!_windows.TryGetValue(id, out var window)) return;

        _windows.Remove(id);
        window.Close();

        _settings.Current.Widgets.RemoveAll(w => w.Id == id);

        WidgetsChanged?.Invoke();
        SaveLayout();
    }

    public void Duplicate(string id)
    {
        var source = _settings.Current.Widgets
            .FirstOrDefault(w => w.Id == id);
        if (source is null) return;

        var copy = source.Clone();
        copy.X = source.X + 24;
        copy.Y = source.Y + 24;

        _settings.Current.Widgets.Add(copy);
        CreateWindow(copy);

        WidgetsChanged?.Invoke();
        SaveLayout();
    }

    /// <summary>Closes every window and recreates from current settings.</summary>
    public void RebuildAll()
    {
        CloseAll();
        LoadFromSettings();
    }

    public void RefreshWindow(WidgetInstance instance)
    {
        if (!_windows.TryGetValue(instance.Id, out var window)) return;

        window.UpdateFromInstance();
        window.UpdateChrome();
        window.NotifyOptionsChanged();
    }

    // ------------------------------------------------------------------
    // Modes
    // ------------------------------------------------------------------

    public void SetEditMode(bool enabled)
    {
        if (EditMode == enabled) return;

        EditMode = enabled;
        _settings.Current.EditMode = enabled;

        foreach (var window in _windows.Values)
        {
            window.UpdateChrome();

            if (enabled)
                window.Activate();
            else
                window.PlaceZOrder();
        }

        EditModeChanged?.Invoke();
        SaveLayout();
    }

    public void ToggleEditMode() => SetEditMode(!EditMode);

    public void SetVisibleAll(bool visible)
    {
        if (WidgetsVisible == visible) return;

        WidgetsVisible = visible;
        _settings.Current.WidgetsVisible = visible;

        foreach (var window in _windows.Values)
        {
            if (visible && window.Instance.Visible)
                window.Show();
            else
                window.Hide();
        }

        WidgetsChanged?.Invoke();
        SaveLayout();
    }

    public void ToggleVisible() => SetVisibleAll(!WidgetsVisible);

    /// <summary>Shows / hides a single widget instance.</summary>
    public void SetWidgetVisible(WidgetInstance instance, bool visible)
    {
        instance.Visible = visible;

        if (_windows.TryGetValue(instance.Id, out var window) &&
            WidgetsVisible)
        {
            if (visible) window.Show();
            else window.Hide();
        }

        WidgetsChanged?.Invoke();
        SaveLayout();
    }

    public void OpenSettings(WidgetInstance instance) =>
        SettingsRequested?.Invoke(instance);

    // ------------------------------------------------------------------
    // Layout
    // ------------------------------------------------------------------

    public void SaveLayout()
    {
        foreach (var window in _windows.Values)
        {
            var instance = window.Instance;
            instance.X = window.Left;
            instance.Y = window.Top;
            instance.Width = window.Width;
            instance.Height = window.Height;
        }

        _settings.Save();
    }

    /// <summary>Moves widgets that ended up outside the visible area back.</summary>
    public void RestoreOffscreen()
    {
        double vx = SystemParameters.VirtualScreenLeft;
        double vy = SystemParameters.VirtualScreenTop;
        double vw = SystemParameters.VirtualScreenWidth;
        double vh = SystemParameters.VirtualScreenHeight;

        foreach (var window in _windows.Values)
        {
            var (x, y) = GeometryHelper.ClampToArea(
                window.Left, window.Top, window.Width, window.Height,
                vx, vy, vw, vh);

            window.Left = x;
            window.Top = y;
            window.SavePosition();
        }

        SaveLayout();
    }

    public void RepositionAll()
    {
        foreach (var window in _windows.Values)
        {
            window.UpdateFromInstance();
            window.PlaceZOrder();
        }
    }

    public void CloseAll()
    {
        foreach (var window in _windows.Values)
        {
            try { window.Close(); }
            catch { }
        }

        _windows.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CloseAll();
    }
}
