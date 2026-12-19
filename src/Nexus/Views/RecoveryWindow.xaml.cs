using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using NexusDesktop.Services;

namespace NexusDesktop.Views;

public partial class RecoveryWindow : Window
{
    private readonly bool _standalone;

    public RecoveryWindow(StartupReport? report, bool standalone)
    {
        InitializeComponent();
        _standalone = standalone;

        if (standalone)
        {
            Title = "NEXUS Desktop — Восстановление (отдельный процесс)";
            SummaryText.Text =
                "Окно восстановления запущено отдельным процессом. " +
                "Здесь можно отключить проблемный виджет, восстановить " +
                "настройки или открыть диагностику — даже если основное " +
                "приложение зависло.";
            ContinueButton.Content = "Запустить обычный режим";
            SafeModeButton.Content = "Запустить безопасный режим";
            NoWidgetsButton.Visibility = Visibility.Collapsed;
        }
        else if (report is null)
        {
            SummaryText.Text =
                "Предыдущий запуск не завершился. Выберите, как " +
                "продолжить.";
        }
        else
        {
            SummaryText.Text =
                $"Предыдущий запуск ({report.StartedAt:dd.MM.yyyy HH:mm}) " +
                "не завершился — приложение было закрыто или упало на " +
                "этапе ниже.";
        }

        if (report is not null)
        {
            StageText.Text = "Этап запуска: " +
                (string.IsNullOrEmpty(report.Stage)
                    ? "неизвестен" : report.Stage);
            WidgetText.Text = "Последний виджет: " +
                (string.IsNullOrWhiteSpace(report.WidgetName)
                    ? "—"
                    : $"{report.WidgetName} ({report.WidgetId})");
            ErrorText.Text = "Последняя ошибка: " +
                (string.IsNullOrEmpty(report.Error)
                    ? "не записана" : report.Error);
        }
    }

    private void SafeMode_Click(object sender, RoutedEventArgs e)
    {
        if (_standalone) Spawn("--safe-mode");
        else App.ContinueStartup(skipWidgets: true, trayMode: App.Args.Tray);
    }

    private void NoWidgets_Click(object sender, RoutedEventArgs e)
    {
        if (_standalone) Spawn("--disable-widgets");
        else App.ContinueStartup(skipWidgets: true, trayMode: App.Args.Tray);
    }

    private void DisableLast_Click(object sender, RoutedEventArgs e)
    {
        var ok = App.RecoveryDisableLastWidget();
        if (ok && !_standalone)
        {
            // Виджет отключён — безопасно продолжаем обычный запуск.
            App.ContinueStartup(skipWidgets: false,
                trayMode: App.Args.Tray);
        }
    }

    private void RestoreSettings_Click(object sender, RoutedEventArgs e)
    {
        var ok = App.RecoveryRestoreSettings();
        if (ok && !_standalone)
        {
            App.ContinueStartup(skipWidgets: false,
                trayMode: App.Args.Tray);
        }
    }

    private void Diagnostics_Click(object sender, RoutedEventArgs e)
    {
        App.OpenDiagnosticsProcess();
    }

    private void Continue_Click(object sender, RoutedEventArgs e)
    {
        if (_standalone) Spawn("");
        else App.ContinueStartup(skipWidgets: false,
            trayMode: App.Args.Tray);
    }

    /// <summary>
    /// Запуск отдельного экземпляра (см. App.SpawnInstance): при
    /// занятом основном мьютексе подсказываем закрыть зависший процесс.
    /// </summary>
    private void Spawn(string args)
    {
        if (App.SpawnInstance(args, this))
        {
            if (Application.Current is App app) app.Shutdown();
        }
    }
}
