using System;
using System.Collections.ObjectModel;
using System.Linq;
using NexusDesktop.Models;

namespace NexusDesktop.ViewModels;

public class ProfilesViewModel : ViewModelBase
{
    public ProfilesViewModel()
    {
        Apply = new RelayCommand(parameter =>
        {
            if (parameter is string name)
                ApplyProfile(name);
        });

        SaveCurrent = new RelayCommand(parameter =>
        {
            if (parameter is string name)
                SaveTo(name);
        });

        Delete = new RelayCommand(parameter =>
        {
            if (parameter is string name)
                DeleteProfile(name);
        });

        CreateCustom = new RelayCommand(() =>
        {
            var name = NextCustomName();
            SaveTo(name);
        });
    }

    public string Heading => "Профили";
    public string Subheading =>
        "Состояния рабочего стола: виджеты, тема и мини-плеер";
    public string GameNote =
        "Игровой режим снижает частоту обновления виджетов, скрывает " +
        "дополнительные оверлеи и приостанавливает анимации. " +
        "NEXUS не вмешивается в процессы игр.";

    public ObservableCollection<string> ProfileNames { get; } = new();

    public string ActiveProfile => App.Settings.Current.ActiveProfile;

    public bool GameMode
    {
        get => App.Settings.Current.GameMode;
        set
        {
            App.Settings.Current.GameMode = value;
            App.Settings.Save();
            App.ApplyGameMode();
            OnPropertyChanged();
        }
    }

    public RelayCommand Apply { get; }
    public RelayCommand SaveCurrent { get; }
    public RelayCommand Delete { get; }
    public RelayCommand CreateCustom { get; }

    public bool CanDelete(string name)
    {
        var profile = App.Settings.Current.Profiles
            .FirstOrDefault(p => p.Name == name);
        return profile is { BuiltIn: false };
    }

    private ProfileModel? Find(string name) =>
        App.Settings.Current.Profiles.FirstOrDefault(p => p.Name == name);

    public void ApplyProfile(string name)
    {
        var profile = Find(name);
        if (profile is null || App.Settings is null) return;

        var settings = App.Settings.Current;

        // Snapshot the current state into the profile being left.
        var previous = Find(settings.ActiveProfile);
        if (previous is not null)
            SnapshotInto(previous, settings);

        settings.ActiveProfile = name;

        // Restore widgets (replace instances with deep copies).
        settings.Widgets = profile.Widgets
            .Select(w => w.Clone())
            .ToList();

        if (profile.Theme is not null)
            settings.Theme = Clone(profile.Theme);

        if (profile.MiniPlayer is not null)
            settings.MiniPlayer = Clone(profile.MiniPlayer);

        settings.WidgetsVisible = profile.WidgetsVisible;

        App.Settings.Save();
        App.ApplyTheme();
        App.Widgets?.RebuildAll();
        App.RefreshOverlay();

        OnPropertyChanged(nameof(ActiveProfile));
        RefreshNames();
    }

    private static T Clone<T>(T value)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(value,
            JsonDefaults.Options);
        return System.Text.Json.JsonSerializer.Deserialize<T>(json,
            JsonDefaults.Options)!;
    }

    public void SaveTo(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;

        var settings = App.Settings.Current;
        var profile = Find(name);

        if (profile is null)
        {
            profile = new ProfileModel { Name = name, BuiltIn = false };
            settings.Profiles.Add(profile);
        }

        SnapshotInto(profile, settings);
        settings.ActiveProfile = name;

        App.Settings.Save();
        RefreshNames();
        OnPropertyChanged(nameof(ActiveProfile));
    }

    private static void SnapshotInto(ProfileModel profile, AppSettings settings)
    {
        profile.Widgets = settings.Widgets.Select(w => w.Clone()).ToList();
        profile.Theme = Clone(settings.Theme);
        profile.MiniPlayer = Clone(settings.MiniPlayer);
        profile.WidgetsVisible = settings.WidgetsVisible;
    }

    private void DeleteProfile(string name)
    {
        var profile = Find(name);
        if (profile is null || profile.BuiltIn) return;

        App.Settings.Current.Profiles.Remove(profile);
        App.Settings.Save();
        RefreshNames();
    }

    private string NextCustomName()
    {
        int index = 1;
        string name;
        do
        {
            name = $"Мой профиль {index++}";
        } while (Find(name) is not null);

        return name;
    }

    private void RefreshNames()
    {
        ProfileNames.Clear();
        foreach (var profile in App.Settings.Current.Profiles)
            ProfileNames.Add(profile.Name);
    }

    public void Attach()
    {
        RefreshNames();
        OnPropertyChanged(nameof(ActiveProfile));
        OnPropertyChanged(nameof(GameMode));
    }

    public void Detach() { }
}
