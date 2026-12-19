using System;
using System.IO;
using System.Text.Json;
using NexusDesktop.Models;

namespace NexusDesktop.Services;

/// <summary>Отчёт о запуске для окна восстановления и диагностики.</summary>
public sealed class StartupReport
{
    public string? Stage { get; set; }
    public string? WidgetId { get; set; }
    public string? WidgetName { get; set; }
    public string? Error { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? LastSuccessAt { get; set; }
    public bool InProgress { get; set; }
    public string? Version { get; set; }
}

/// <summary>
/// Отмечает этапы запуска в launch-state.json и обнаруживает
/// незавершённый (упавший или зависший) прошлый запуск:
/// если предыдущий старт не дошёл до Completed — при следующем
/// старте показывается окно восстановления.
/// Файл маленький, запись быстрая; личные данные не сохраняются.
/// </summary>
public static class StartupTracker
{
    private static readonly object Gate = new();

    private static string StatePath =>
        Path.Combine(App.Settings?.Folder
            ?? Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "NexusDesktop", "Settings"),
            "launch-state.json");

    private static StartupReport _current = new();

    /// <summary>Старт нового запуска. Возвращает true, если прошлый
    /// запуск не завершился (крэш/зависание) — нужно окно восстановления.</summary>
    public static bool BeginLaunch(out StartupReport? previous)
    {
        lock (Gate)
        {
            previous = ReadFile();

            bool failedRun = previous is { InProgress: true } &&
                (DateTime.Now - previous.StartedAt) < TimeSpan.FromHours(24);

            _current = new StartupReport
            {
                InProgress = true,
                StartedAt = DateTime.Now,
                Stage = "init",
                LastSuccessAt = previous?.LastSuccessAt,
                Version = App.VersionText
            };
            WriteFile(_current);

            if (failedRun)
            {
                DiagnosticLog.Warn("Startup",
                    $"Прошлый запуск не завершился: этап " +
                    $"'{previous?.Stage}', виджет " +
                    $"'{previous?.WidgetName ?? previous?.WidgetId}', " +
                    $"ошибка: {previous?.Error ?? "нет"}");
            }

            return failedRun;
        }
    }

    /// <summary>Зафиксировать текущий этап запуска.</summary>
    public static void Stage(string stage)
    {
        lock (Gate)
        {
            _current.Stage = stage;
            WriteFile(_current);
        }
        DiagnosticLog.Info("Startup", $"Этап: {stage}");
    }

    /// <summary>Виджет начинает создаваться.</summary>
    public static void WidgetStarting(string id, string name)
    {
        lock (Gate)
        {
            _current.WidgetId = id;
            _current.WidgetName = name;
            _current.Stage = $"widget:{name}";
            WriteFile(_current);
        }
    }

    /// <summary>Сбой конкретного виджета (не прерывает запуск).</summary>
    public static void WidgetFailed(string id, string name, string error)
    {
        lock (Gate)
        {
            _current.WidgetId = id;
            _current.WidgetName = name;
            _current.Error = error;
            WriteFile(_current);
        }
        DiagnosticLog.Error("Startup",
            $"Виджет '{name}' не загрузился: {error}");
    }

    /// <summary>Зафиксировать ошибку этапа.</summary>
    public static void StageFailed(string stage, string error)
    {
        lock (Gate)
        {
            _current.Stage = stage;
            _current.Error = error;
            WriteFile(_current);
        }
        DiagnosticLog.Error("Startup",
            $"Этап '{stage}' завершился ошибкой: {error}");
    }

    /// <summary>Запуск завершён успешно.</summary>
    public static void Completed()
    {
        lock (Gate)
        {
            _current.InProgress = false;
            _current.Stage = "completed";
            _current.Error = null;
            _current.LastSuccessAt = DateTime.Now;
            WriteFile(_current);
        }
        DiagnosticLog.Info("Startup", "Запуск завершён успешно");
    }

    /// <summary>Прочитать состояние последнего запуска (для диагностики).</summary>
    public static StartupReport LoadReport()
    {
        lock (Gate)
        {
            return ReadFile() ?? new StartupReport();
        }
    }

    private static StartupReport? ReadFile()
    {
        try
        {
            if (!File.Exists(StatePath)) return null;
            var json = File.ReadAllText(StatePath);
            return JsonSerializer.Deserialize<StartupReport>(json,
                JsonDefaults.Options);
        }
        catch
        {
            return null;
        }
    }

    private static void WriteFile(StartupReport report)
    {
        try
        {
            var dir = Path.GetDirectoryName(StatePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var tmp = StatePath + ".tmp";
            File.WriteAllText(tmp,
                JsonSerializer.Serialize(report, JsonDefaults.Options));
            File.Move(tmp, StatePath, overwrite: true);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Warn("Startup",
                "Не удалось записать launch-state.json: " + ex.Message);
        }
    }
}
