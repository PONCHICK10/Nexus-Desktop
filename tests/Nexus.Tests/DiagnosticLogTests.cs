using System;
using System.IO;
using System.Linq;
using NexusDesktop.Services;
using Xunit;

namespace NexusDesktop.Tests;

/// <summary>
/// Диагностический журнал: запись, чтение, ротация по размеру.
/// </summary>
public sealed class DiagnosticLogTests : IDisposable
{
    private const string Marker = "NEXUS-TEST-MARKER";

    public DiagnosticLogTests()
    {
        // Гарантируем чистую точку для проверок ротации.
        if (File.Exists(DiagnosticLog.FilePath))
        {
            try { File.Delete(DiagnosticLog.FilePath); } catch { }
        }

        for (var i = 1; i < DiagnosticLog.MaxFiles; i++)
        {
            var old = Path.Combine(DiagnosticLog.FolderPath,
                $"nexus-desktop.{i}.log");
            if (File.Exists(old))
            {
                try { File.Delete(old); } catch { }
            }
        }
    }

    [Fact]
    public void Info_WritesLineWithCategoryAndMessage()
    {
        DiagnosticLog.Info("Test", $"{Marker} hello");

        Assert.True(File.Exists(DiagnosticLog.FilePath));
        var text = DiagnosticLog.ReadAll();
        Assert.Contains(Marker, text);
        Assert.Contains("[Test]", text);
        Assert.Contains("INFO", text);
    }

    [Fact]
    public void Error_WritesExceptionType()
    {
        DiagnosticLog.Error("Test", $"{Marker} failure",
            new InvalidOperationException("boom"));

        var text = DiagnosticLog.ReadAll();
        Assert.Contains(Marker, text);
        Assert.Contains("InvalidOperationException", text);
        Assert.Contains("ERROR", text);
    }

    [Fact]
    public void Tail_ReturnsRecentLines()
    {
        DiagnosticLog.Info("Test", $"{Marker} tail-1");
        DiagnosticLog.Info("Test", $"{Marker} tail-2");

        var tail = DiagnosticLog.Tail(5);
        Assert.NotEmpty(tail);
        Assert.Contains(tail, l => l.Contains($"{Marker} tail-2"));
    }

    [Fact]
    public void Rotation_MovesOversizedLogAside()
    {
        // Создаём файл больше лимита — следующая запись должна
        // ротировать его в nexus-desktop.1.log.
        Directory.CreateDirectory(DiagnosticLog.FolderPath);
        File.WriteAllBytes(DiagnosticLog.FilePath,
            new byte[DiagnosticLog.MaxFileBytes + 16]);

        DiagnosticLog.Info("Test", $"{Marker} after-rotation");

        var rotated = Path.Combine(DiagnosticLog.FolderPath,
            "nexus-desktop.1.log");
        Assert.True(File.Exists(rotated),
            "Ожидалась ротация в nexus-desktop.1.log");
        Assert.True(new FileInfo(DiagnosticLog.FilePath).Length <
                    DiagnosticLog.MaxFileBytes);
        Assert.Contains(Marker, File.ReadAllText(DiagnosticLog.FilePath));
    }

    [Fact]
    public void Tail_WhenMissingFile_ReturnsEmpty()
    {
        if (File.Exists(DiagnosticLog.FilePath))
            File.Delete(DiagnosticLog.FilePath);

        Assert.Empty(DiagnosticLog.Tail(10));
    }

    public void Dispose()
    {
        // Тестовый мусор не оставляем: удаляем файлы, созданные тестами.
        try
        {
            if (File.Exists(DiagnosticLog.FilePath))
                File.Delete(DiagnosticLog.FilePath);
            var rotated = Path.Combine(DiagnosticLog.FolderPath,
                "nexus-desktop.1.log");
            if (File.Exists(rotated))
                File.Delete(rotated);
        }
        catch
        {
            // Игнорируем.
        }
    }
}
