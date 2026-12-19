using System;
using System.IO;
using NexusDesktop.Models;
using NexusDesktop.Services;
using Xunit;

namespace NexusDesktop.Tests;

public class SettingsServiceTests : IDisposable
{
    private readonly string _folder =
        Path.Combine(Path.GetTempPath(),
            "nexus-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); }
        catch { }
    }

    private SettingsService CreateService()
    {
        Directory.CreateDirectory(_folder);
        return new SettingsService(_folder);
    }

    [Fact]
    public void Load_WithoutFile_ReturnsDefaults()
    {
        var service = CreateService();
        var settings = service.Load();

        Assert.Equal(2, settings.Version);
        Assert.Equal("Crimson", settings.Theme.Name);
        Assert.Empty(settings.Widgets);
        Assert.True(settings.MiniPlayer.Enabled);
        Assert.Equal("Ctrl+Alt+E", settings.Hotkeys.EditDesktop);
    }

    [Fact]
    public void Load_NaNWidgetGeometry_ReplacedWithFiniteDefaults()
    {
        Directory.CreateDirectory(_folder);

        // NaN сериализуется в именованном литерале (как в реальных
        // настройках WindowPlacement) и не должен проникать в
        // раскладку виджетов.
        var broken = new AppSettings();
        broken.Widgets.Add(new WidgetInstance
        {
            Type = WidgetTypes.Clock,
            Name = "Сломанный",
            X = double.NaN,
            Y = double.NaN,
            Width = double.NaN,
            Height = double.NaN,
            Scale = double.NaN
        });
        File.WriteAllText(Path.Combine(_folder, "settings.json"),
            System.Text.Json.JsonSerializer.Serialize(broken,
                JsonDefaults.Options));

        var service = CreateService();
        var settings = service.Load();

        var widget = Assert.Single(settings.Widgets);
        Assert.True(double.IsFinite(widget.X));
        Assert.True(double.IsFinite(widget.Y));
        Assert.True(double.IsFinite(widget.Width));
        Assert.True(double.IsFinite(widget.Height));
        Assert.True(double.IsFinite(widget.Scale));
    }

    [Fact]
    public void Load_SystemMonitorSettings_ClampsIntervalAndDefaults()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"),
            "{\"version\":2,\"SystemMonitor\":{\"IntervalMs\":50," +
            "\"GpuEnabled\":false}}");

        var service = CreateService();
        var settings = service.Load();

        Assert.Equal(1000, settings.SystemMonitor.IntervalMs);
        Assert.False(settings.SystemMonitor.GpuEnabled);
        Assert.True(settings.SystemMonitor.TemperatureEnabled);

        // Без секции — значения по умолчанию (2 с).
        File.Delete(Path.Combine(_folder, "settings.json"));
        var service2 = CreateService();
        var settings2 = service2.Load();
        Assert.Equal(2000, settings2.SystemMonitor.IntervalMs);
        Assert.True(settings2.SystemMonitor.NetworkEnabled);
    }

    [Fact]
    public void WidgetInstance_Disabled_DefaultsToFalse_AndRoundTrips()
    {
        var instance = new WidgetInstance();
        Assert.False(instance.Disabled);

        instance.Disabled = true;
        var json = System.Text.Json.JsonSerializer.Serialize(instance,
            JsonDefaults.Options);
        var copy = System.Text.Json.JsonSerializer
            .Deserialize<WidgetInstance>(json, JsonDefaults.Options);

        Assert.NotNull(copy);
        Assert.True(copy!.Disabled);
        Assert.Equal(instance.Id, copy.Id);
    }

    [Fact]
    public void Load_MigratesLegacyV1_CreatesClockWidgetAndBackup()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"),
            "{\"ClockEnabled\":false,\"ClockX\":123,\"ClockY\":456}");

        var service = CreateService();
        var settings = service.Load();

        var clock = Assert.Single(settings.Widgets);
        Assert.Equal(WidgetTypes.Clock, clock.Type);
        Assert.Equal(123, clock.X, 3);
        Assert.Equal(456, clock.Y, 3);
        Assert.False(clock.Visible);

        Assert.True(File.Exists(Path.Combine(_folder, "settings.json.v1.bak")));
    }

    [Fact]
    public void SaveNow_And_Load_RoundTripsValues()
    {
        var service = CreateService();
        var settings = service.Load();

        settings.Theme.Name = "Oled";
        settings.MiniPlayer.OffsetX = 300;
        settings.Audio.DeviceAId = "test-device-a";
        settings.Widgets.Add(new WidgetInstance
        {
            Type = WidgetTypes.Notes,
            Name = "Мои заметки",
            X = 10,
            Y = 20,
            Width = 300,
            Height = 220
        });

        service.SaveNow();

        var reloaded = new SettingsService(_folder).Load();
        Assert.Equal("Oled", reloaded.Theme.Name);
        Assert.Equal(300, reloaded.MiniPlayer.OffsetX);
        Assert.Equal("test-device-a", reloaded.Audio.DeviceAId);

        var widget = Assert.Single(reloaded.Widgets);
        Assert.Equal(WidgetTypes.Notes, widget.Type);
        Assert.Equal("Мои заметки", widget.Name);
        Assert.Equal(300, widget.Width);
    }

    [Fact]
    public void Load_CorruptFile_FallsBackToDefaultsAndKeepsCopy()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"),
            "{ this is not valid json !!!");

        var service = CreateService();
        var settings = service.Load();

        Assert.Equal(2, settings.Version);
        Assert.Empty(settings.Widgets);

        var corruptCopies = Directory.GetFiles(_folder, "settings.corrupt-*.json");
        Assert.NotEmpty(corruptCopies);
    }

    [Fact]
    public void Load_CorruptFileWithBackup_RecoversFromBackup()
    {
        Directory.CreateDirectory(_folder);
        var folder = _folder;

        File.WriteAllText(Path.Combine(folder, "settings.json"), "garbage!!");
        File.WriteAllText(Path.Combine(folder, "settings.json.bak"),
            System.Text.Json.JsonSerializer.Serialize(new AppSettings
            {
                Version = 2,
                Theme = new ThemeSettings { Name = "Neon" }
            }, JsonDefaults.Options));

        var service = CreateService();
        var settings = service.Load();

        Assert.Equal("Neon", settings.Theme.Name);
    }

    [Fact]
    public void ExportImport_RoundTrips()
    {
        var service = CreateService();
        var settings = service.Load();
        settings.Theme.Name = "FluentLight";
        settings.MiniPlayer.Width = 420;
        settings.Widgets.Add(new WidgetInstance
        {
            Type = WidgetTypes.Clock,
            Name = "Экспортные часы"
        });
        service.SaveNow();

        var archive = Path.Combine(_folder, "Nexus-Backup.nexus");
        service.Export(archive);
        Assert.True(File.Exists(archive));

        // Wipe and import back.
        var other = new SettingsService(_folder);
        other.Reset();

        var ok = other.Import(archive, out var error);
        Assert.True(ok, error);
        Assert.Equal("FluentLight", other.Current.Theme.Name);
        Assert.Equal(420, other.Current.MiniPlayer.Width);
        Assert.Single(other.Current.Widgets);
    }

    [Fact]
    public void Import_RejectsGarbageArchive()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "bad.nexus");
        File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4, 5 });

        var service = CreateService();
        var ok = service.Import(path, out var error);

        Assert.False(ok);
        Assert.NotEmpty(error);
    }

    [Fact]
    public void Normalize_ClampsWidgetGeometry()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "settings.json");

        var settings = new AppSettings();
        settings.Widgets.Add(new WidgetInstance
        {
            Type = WidgetTypes.Clock,
            Width = 5000,
            Height = 5,
            Scale = 99,
            FontSize = 500,
            CornerRadius = 900,
            BackgroundOpacity = 7
        });
        File.WriteAllText(path,
            System.Text.Json.JsonSerializer.Serialize(settings,
                JsonDefaults.Options));

        var loaded = new SettingsService(_folder).Load();
        var widget = Assert.Single(loaded.Widgets);

        Assert.Equal(1200, widget.Width);
        Assert.Equal(60, widget.Height);
        Assert.Equal(4, widget.Scale);
        Assert.Equal(72, widget.FontSize);
        Assert.Equal(48, widget.CornerRadius);
        Assert.Equal(1, widget.BackgroundOpacity);
    }
}
