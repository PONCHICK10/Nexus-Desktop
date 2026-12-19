using System;
using System.Linq;
using System.Windows;
using NexusDesktop.Models;

namespace NexusDesktop.Widgets;

/// <summary>
/// Central catalogue of widget types. Adding a new widget type only
/// requires a descriptor entry plus its view.
/// </summary>
public static class WidgetRegistry
{
    public sealed record Descriptor(
        string Type,
        string Title,
        string Description,
        double DefaultWidth,
        double DefaultHeight,
        bool ClickThrough,
        Func<WidgetInstance, UIElement> CreateView);

    public static readonly Descriptor[] All =
    {
        new(WidgetTypes.Clock, "Часы",
            "Цифровые часы с датой и красной акцентной линией",
            250, 130, true,
            instance => new ClockWidgetView(instance)),

        new(WidgetTypes.Music, "Музыка",
            "Обложка, трек и управление воспроизведением",
            320, 120, false,
            instance => new MusicWidgetView(instance)),

        new(WidgetTypes.Audio, "Аудио",
            "Переключение наушников и динамиков, громкость",
            300, 110, false,
            instance => new AudioWidgetView(instance)),

        new(WidgetTypes.System, "Мониторинг системы",
            "Реальная загрузка CPU, памяти, GPU и температуры",
            280, 180, true,
            instance => new SystemWidgetView(instance)),

        new(WidgetTypes.Notes, "Заметки",
            "Текстовая заметка с автосохранением",
            260, 200, false,
            instance => new NotesWidgetView(instance)),

        new(WidgetTypes.QuickLaunch, "Быстрый запуск",
            "Ярлыки приложений, папок и сайтов",
            240, 220, false,
            instance => new QuickLaunchWidgetView(instance)),

        new(WidgetTypes.Network, "Интернет",
            "Реальная скорость загрузки и отдачи",
            230, 100, true,
            instance => new NetworkWidgetView(instance)),
    };

    public static Descriptor? Find(string? type) =>
        All.FirstOrDefault(d => d.Type == type);

    public static string DefaultName(string type) =>
        Find(type)?.Title ?? "Виджет";
}
