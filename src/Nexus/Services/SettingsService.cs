using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Text;
using System.Text.Json;
using NexusDesktop.Models;

namespace NexusDesktop.Services;

/// <summary>
/// Loads, migrates, atomically stores and exports application settings.
/// </summary>
public sealed class SettingsService
{
    public const int CurrentVersion = 2;

    private readonly object _gate = new();
    private readonly System.Threading.Timer _debounce;
    private AppSettings _current = new();
    private bool _dirty;

    public SettingsService(string? folderOverride = null)
    {
        Folder = folderOverride ?? ResolveFolder();
        FileName = Path.Combine(Folder, "settings.json");
        _debounce = new System.Threading.Timer(_ => FlushIfDirty(), null,
            Timeout.Infinite, Timeout.Infinite);
    }

    public string Folder { get; }
    public string FileName { get; }

    public AppSettings Current
    {
        get { lock (_gate) return _current; }
    }

    public event Action? Saved;

    /// <summary>
    /// Portable mode stores settings next to the executable when a
    /// portable.flag file is present and the directory is writable.
    /// </summary>
    private static string ResolveFolder()
    {
        var local = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NexusDesktop", "Settings");

        try
        {
            var baseDir = AppContext.BaseDirectory;
            if (File.Exists(Path.Combine(baseDir, "portable.flag")))
            {
                var probe = Path.Combine(baseDir, "NexusData", "Settings");
                Directory.CreateDirectory(probe);
                File.WriteAllText(Path.Combine(probe, ".write-test"), "ok");
                return probe;
            }
        }
        catch
        {
            // fall back to local app data
        }

        return local;
    }

    /// <summary>Loads settings, migrating a 0.1.0 file when present.</summary>
    public AppSettings Load()
    {
        lock (_gate)
        {
            _current = LoadCore();
            return _current;
        }
    }

    private AppSettings LoadCore()
    {
        string? raw = ReadFile(FileName);

        if (raw is null)
        {
            var backup = FileName + ".bak";
            raw = ReadFile(backup);
            if (raw is null) return new AppSettings();
        }

        try
        {
            using var doc = JsonDocument.Parse(raw);
            int version = doc.RootElement.TryGetProperty("version", out var v) &&
                         v.ValueKind == JsonValueKind.Number
                ? v.GetInt32()
                : doc.RootElement.TryGetProperty("Version", out var v2) &&
                  v2.ValueKind == JsonValueKind.Number
                    ? v2.GetInt32()
                    : 1;

            if (version >= CurrentVersion)
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(raw,
                    JsonDefaults.Options);
                if (settings is not null)
                {
                    Normalize(settings);
                    return settings;
                }
            }

            // Legacy 0.1.0 file: back it up, then migrate.
            return MigrateV1(raw);
        }
        catch (JsonException)
        {
            // Corrupt file: keep a copy for inspection and try the backup.
            TryKeepCorruptCopy(raw);

            var backup = ReadFile(FileName + ".bak");
            if (backup is not null)
            {
                try
                {
                    var settings = JsonSerializer.Deserialize<AppSettings>(backup,
                        JsonDefaults.Options);
                    if (settings is not null)
                    {
                        Normalize(settings);
                        return settings;
                    }
                }
                catch (JsonException) { }
            }

            return new AppSettings();
        }
    }

    private AppSettings MigrateV1(string raw)
    {
        try
        {
            // Preserve the original file before first migration.
            var keep = FileName + ".v1.bak";
            if (!File.Exists(keep))
                File.Copy(FileName, keep, overwrite: true);
        }
        catch { }

        try
        {
            var legacy = JsonSerializer.Deserialize<LegacySettingsV1>(raw,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? new LegacySettingsV1();

            var settings = new AppSettings();

            var clock = new WidgetInstance
            {
                Type = WidgetTypes.Clock,
                Name = "Часы",
                X = legacy.ClockX,
                Y = legacy.ClockY,
                Width = 250,
                Height = 126,
                Visible = legacy.ClockEnabled
            };
            settings.Widgets.Add(clock);

            Normalize(settings);
            SaveNow(settings);
            return settings;
        }
        catch
        {
            return new AppSettings();
        }
    }

    private static void Normalize(AppSettings settings)
    {
        if (settings.MainWindow.Width < 640)
            settings.MainWindow.Width = 940;
        if (settings.MainWindow.Height < 480)
            settings.MainWindow.Height = 620;

        settings.Widgets ??= new List<WidgetInstance>();
        settings.Profiles ??= ProfileModel.CreateDefaults();
        settings.Hotkeys ??= new HotkeySettings();
        settings.Audio ??= new AudioSettings();
        settings.MiniPlayer ??= new MiniPlayerSettings();
        settings.Theme ??= new ThemeSettings();
        settings.SystemMonitor ??= new SystemMonitorSettings();
        settings.ColorHistory ??= new List<string>();
        settings.ColorFavorites ??= new List<string>();

        settings.SystemMonitor.IntervalMs =
            Math.Clamp(settings.SystemMonitor.IntervalMs, 1000, 60000);

        settings.MiniPlayer.Width = Math.Clamp(settings.MiniPlayer.Width, 200, 800);
        settings.MiniPlayer.Height = Math.Clamp(settings.MiniPlayer.Height, 32, 120);
        settings.MiniPlayer.CoverSize =
            Math.Clamp(settings.MiniPlayer.CoverSize, 16, 96);
        settings.MiniPlayer.FontSize =
            Math.Clamp(settings.MiniPlayer.FontSize, 9, 24);

        foreach (var widget in settings.Widgets)
        {
            // Math.Clamp(NaN, …) возвращает NaN — сначала лечим
            // нефинитные значения, иначе раскладка получает NaN и
            // падает на layout/measure.
            if (!double.IsFinite(widget.X)) widget.X = 40;
            if (!double.IsFinite(widget.Y)) widget.Y = 40;
            if (!double.IsFinite(widget.Width)) widget.Width = 260;
            if (!double.IsFinite(widget.Height)) widget.Height = 130;
            if (!double.IsFinite(widget.Scale)) widget.Scale = 1.0;
            if (!double.IsFinite(widget.FontSize)) widget.FontSize = 14;
            if (!double.IsFinite(widget.CornerRadius)) widget.CornerRadius = 14;
            if (!double.IsFinite(widget.BackgroundOpacity))
                widget.BackgroundOpacity = 1.0;

            widget.Width = Math.Clamp(widget.Width, 80, 1200);
            widget.Height = Math.Clamp(widget.Height, 60, 900);
            widget.Scale = Math.Clamp(widget.Scale, 0.25, 4);
            widget.FontSize = Math.Clamp(widget.FontSize, 6, 72);
            widget.CornerRadius = Math.Clamp(widget.CornerRadius, 0, 48);
            widget.BackgroundOpacity =
                Math.Clamp(widget.BackgroundOpacity, 0, 1);
        }
    }

    private static string? ReadFile(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch
        {
            return null;
        }
    }

    private void TryKeepCorruptCopy(string raw)
    {
        try
        {
            var keep = Path.Combine(Folder,
                $"settings.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.WriteAllText(keep, raw);
        }
        catch { }
    }

    /// <summary>Marks settings dirty; writes are debounced and atomic.</summary>
    public void Save()
    {
        lock (_gate) _dirty = true;
        _debounce.Change(400, Timeout.Infinite);
    }

    public void SaveNow() => SaveNow(Current);

    private void SaveNow(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Folder);

            var json = JsonSerializer.Serialize(settings, JsonDefaults.Options);
            var tmp = FileName + ".tmp";

            File.WriteAllText(tmp, json, new UTF8Encoding(false));

            if (File.Exists(FileName))
            {
                var bak = FileName + ".bak";
                try { File.Copy(FileName, bak, overwrite: true); } catch { }
                File.Move(tmp, FileName, overwrite: true);
            }
            else
            {
                File.Move(tmp, FileName);
            }

            Saved?.Invoke();
        }
        catch { }
    }

    private void FlushIfDirty()
    {
        lock (_gate)
        {
            if (!_dirty) return;
            _dirty = false;
            SaveNow(_current);
        }
    }

    public void Dispose() => _debounce.Dispose();

    /// <summary>Replaces settings with defaults and rewrites the file.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _current = new AppSettings();
            SaveNow(_current);
        }
    }

    // ------------------------------------------------------------------
    // Export / import
    // ------------------------------------------------------------------

    /// <summary>Writes all settings into a single .nexus backup archive.</summary>
    public void Export(string path)
    {
        string json;
        lock (_gate)
        {
            json = JsonSerializer.Serialize(_current, JsonDefaults.Options);
        }

        using var stream = File.Create(path);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);

        var entry = zip.CreateEntry("settings.json");
        using (var writer = new StreamWriter(entry.Open()))
            writer.Write(json);

        var manifest = zip.CreateEntry("manifest.json");
        using (var writer = new StreamWriter(manifest.Open()))
        {
            writer.Write(JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["product"] = "NEXUS Desktop",
                ["format"] = "nexus-backup",
                ["version"] = CurrentVersion.ToString(),
                ["createdUtc"] = DateTimeOffset.UtcNow.ToString("O")
            }, JsonDefaults.Options));
        }
    }

    /// <summary>
    /// Imports a .nexus archive. The payload is validated as JSON settings
    /// only; no commands or paths from the file are ever executed.
    /// </summary>
    public bool Import(string path, out string error)
    {
        error = "";

        try
        {
            using var stream = File.OpenRead(path);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);

            var entry = zip.GetEntry("settings.json");
            if (entry is null)
            {
                error = "Файл не содержит настроек NEXUS.";
                return false;
            }

            string json;
            using (var reader = new StreamReader(entry.Open()))
                json = reader.ReadToEnd();

            if (json.Length > 4 * 1024 * 1024)
            {
                error = "Файл настроек слишком большой.";
                return false;
            }

            var settings = JsonSerializer.Deserialize<AppSettings>(json,
                JsonDefaults.Options);
            if (settings is null)
            {
                error = "Не удалось прочитать настройки.";
                return false;
            }

            Normalize(settings);

            lock (_gate)
            {
                _current = settings;
                SaveNow(settings);
            }

            return true;
        }
        catch (InvalidDataException)
        {
            error = "Файл не является корректной резервной копией.";
            return false;
        }
        catch (Exception ex)
        {
            error = "Импорт не удался: " + ex.Message;
            return false;
        }
    }
}
