using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace NexusDesktop.Services;

/// <summary>
/// Файловый диагностический журнал приложения.
/// Расположение: %LOCALAPPDATA%\NexusDesktop\Logs\nexus-desktop.log.
/// Ротация: не более <see cref="MaxFiles"/> файлов по <see cref="MaxFileBytes"/>
/// байт. В журнал попадают только служебные события приложения (категории,
/// тексты ошибок, состояния сервисов) — никаких содержимого заметок, паролей,
/// имён файлов пользователя или медиаконтента.
/// </summary>
public static class DiagnosticLog
{
    public const string FileName = "nexus-desktop.log";
    public const int MaxFiles = 5;
    public const long MaxFileBytes = 2 * 1024 * 1024;

    private static readonly object Gate = new();
    private static string? _folder;

    /// <summary>Полный путь к папке журналов.</summary>
    public static string FolderPath
    {
        get
        {
            if (_folder != null) return _folder;
            var local = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);
            _folder = Path.Combine(local, "NexusDesktop", "Logs");
            return _folder;
        }
    }

    /// <summary>Полный путь к основному файлу журнала.</summary>
    public static string FilePath => Path.Combine(FolderPath, FileName);

    /// <summary>Записать информационное сообщение.</summary>
    public static void Info(string category, string message) =>
        Write("INFO", category, message, null);

    /// <summary>Записать предупреждение.</summary>
    public static void Warn(string category, string message) =>
        Write("WARN", category, message, null);

    /// <summary>Записать ошибку (со стеком исключения, если он есть).</summary>
    public static void Error(string category, string message,
        Exception? exception = null) =>
        Write("ERROR", category, message, exception);

    /// <summary>Принудительная сброс-запись буфера на диск.</summary>
    public static void Flush()
    {
        lock (Gate)
        {
            // Записи выполняются сразу (AppendAllText), буфера нет.
        }
    }

    /// <summary>Последние строки журнала для отчёта диагностики.</summary>
    public static IReadOnlyList<string> Tail(int lines)
    {
        if (lines <= 0) return Array.Empty<string>();
        try
        {
            lock (Gate)
            {
                if (!File.Exists(FilePath)) return Array.Empty<string>();
                return File.ReadAllLines(FilePath)
                    .TakeLast(lines)
                    .ToArray();
            }
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>Полный текст журнала для копирования в буфер обмена.</summary>
    public static string ReadAll()
    {
        try
        {
            lock (Gate)
            {
                return File.Exists(FilePath)
                    ? File.ReadAllText(FilePath, Encoding.UTF8)
                    : string.Empty;
            }
        }
        catch
        {
            return string.Empty;
        }
    }

    private static void Write(string level, string category,
        string message, Exception? exception)
    {
        try
        {
            var sb = new StringBuilder(160);
            sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"))
              .Append(' ').Append(level.PadRight(5))
              .Append(" [").Append(category).Append("] ")
              .Append(message ?? string.Empty);
            if (exception != null)
                sb.Append(" :: ").Append(exception.GetType().Name)
                  .Append(": ").Append(exception.Message);

            var line = sb.ToString();

            lock (Gate)
            {
                Directory.CreateDirectory(FolderPath);
                RotateIfNeeded();
                File.AppendAllText(FilePath, line + Environment.NewLine,
                    Encoding.UTF8);
            }

            System.Diagnostics.Debug.WriteLine(line);
        }
        catch
        {
            // Журнал не должен ронять приложение.
        }
    }

    private static void RotateIfNeeded()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var info = new FileInfo(FilePath);
            if (info.Length < MaxFileBytes) return;

            // nexus-desktop.log -> nexus-desktop.1.log -> ... -> удаляется.
            for (var i = MaxFiles - 1; i >= 1; i--)
            {
                var src = Path.Combine(FolderPath,
                    $"nexus-desktop.{i}.log");
                var dst = i == MaxFiles - 1
                    ? null
                    : Path.Combine(FolderPath, $"nexus-desktop.{i + 1}.log");
                if (!File.Exists(src)) continue;
                if (dst == null) File.Delete(src);
                else File.Move(src, dst, overwrite: true);
            }

            File.Move(FilePath,
                Path.Combine(FolderPath, "nexus-desktop.1.log"),
                overwrite: true);
        }
        catch
        {
            // Игнорируем ошибки ротации.
        }
    }
}
