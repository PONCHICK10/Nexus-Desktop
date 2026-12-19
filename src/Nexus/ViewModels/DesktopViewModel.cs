using System;
using System.Collections.ObjectModel;
using System.Linq;
using NexusDesktop.Models;
using NexusDesktop.Widgets;

namespace NexusDesktop.ViewModels;

/// <summary>Shared by the «Виджеты» and «Рабочий стол» pages.</summary>
public class DesktopViewModel : ViewModelBase
{
    public DesktopViewModel()
    {
        ToggleEdit = new RelayCommand(() => App.Widgets?.ToggleEditMode());
        ToggleVisible = new RelayCommand(() => App.Widgets?.ToggleVisible());
        RestoreOffscreen = new RelayCommand(() => App.Widgets?.RestoreOffscreen());
        AddClock = new RelayCommand(() => Add(WidgetTypes.Clock));
    }

    public string Heading => "Рабочий стол";
    public string Subheading => "Режим редактирования, слои и разметка";
    public string LayerNote =
        "Порядок слоёв: обычные окна → виджеты NEXUS → значки рабочего " +
        "стола → живые обои Wallpaper Engine. NEXUS не изменяет файлы " +
        "Wallpaper Engine и не перехватывает мышь на всём рабочем столе.";

    public bool EditMode
    {
        get => App.Widgets?.EditMode ?? false;
        set
        {
            App.Widgets?.SetEditMode(value);
            OnPropertyChanged();
        }
    }

    public bool WidgetsVisible
    {
        get => App.Widgets?.WidgetsVisible ?? true;
        set
        {
            App.Widgets?.SetVisibleAll(value);
            OnPropertyChanged();
        }
    }

    public double SnapGrid
    {
        get => App.Settings.Current.SnapGrid;
        set
        {
            App.Settings.Current.SnapGrid = value;
            App.Settings.Save();
            OnPropertyChanged();
        }
    }

    public ObservableCollection<WidgetInstance> Widgets { get; } = new();

    public RelayCommand ToggleEdit { get; }
    public RelayCommand ToggleVisible { get; }
    public RelayCommand RestoreOffscreen { get; }
    public RelayCommand AddClock { get; }

    public void Add(string type)
    {
        try
        {
            App.Widgets?.Add(type);
            App.Navigate("widgets");
        }
        catch (ArgumentException) { }
    }

    public void Attach()
    {
        if (App.Widgets is not null)
        {
            App.Widgets.WidgetsChanged += Refresh;
            App.Widgets.EditModeChanged += Refresh;
        }

        Refresh();
    }

    public void Detach()
    {
        if (App.Widgets is null) return;
        App.Widgets.WidgetsChanged -= Refresh;
        App.Widgets.EditModeChanged -= Refresh;
    }

    private void Refresh()
    {
        Widgets.Clear();
        if (App.Settings is null) return;

        foreach (var widget in App.Settings.Current.Widgets)
            Widgets.Add(widget);

        OnPropertyChanged(nameof(EditMode));
        OnPropertyChanged(nameof(WidgetsVisible));
        OnPropertyChanged(nameof(SnapGrid));
    }
}

public class WidgetsViewModel : ViewModelBase
{
    public WidgetsViewModel()
    {
        Library = WidgetRegistry.All
            .Select(d => new WidgetLibraryItem(d.Type, d.Title, d.Description))
            .ToList();

        Add = new RelayCommand(parameter =>
        {
            if (parameter is string type)
                App.Widgets?.Add(type);
        });
    }

    public string Heading => "Виджеты";
    public string Subheading => "Библиотека виджетов рабочего стола";
    public string EditHint =>
        "Ctrl + Alt + E — режим редактирования. " +
        "В нём доступны перетаскивание, изменение размера, " +
        "дублирование и настройка каждого виджета.";

    public System.Collections.Generic.IReadOnlyList<WidgetLibraryItem> Library { get; }
    public ObservableCollection<WidgetInstance> Widgets { get; } = new();
    public RelayCommand Add { get; }

    public void Attach()
    {
        if (App.Widgets is not null)
            App.Widgets.WidgetsChanged += Refresh;
        Refresh();
    }

    public void Detach()
    {
        if (App.Widgets is not null)
            App.Widgets.WidgetsChanged -= Refresh;
    }

    private void Refresh()
    {
        Widgets.Clear();
        if (App.Settings is null) return;

        foreach (var widget in App.Settings.Current.Widgets)
            Widgets.Add(widget);

        OnPropertyChanged(nameof(Count));
    }

    public int Count => Widgets.Count;

    public void Remove(WidgetInstance instance) =>
        App.Widgets?.Remove(instance.Id);

    public void Duplicate(WidgetInstance instance) =>
        App.Widgets?.Duplicate(instance.Id);

    public void ToggleWidget(WidgetInstance instance) =>
        App.Widgets?.SetWidgetVisible(instance, !instance.Visible);

    public void OpenSettings(WidgetInstance instance) =>
        App.Widgets?.OpenSettings(instance);
}

public sealed record WidgetLibraryItem(
    string Type, string Title, string Description);
