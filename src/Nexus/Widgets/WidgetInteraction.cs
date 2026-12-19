using System;

namespace NexusDesktop.Widgets;

/// <summary>Состояние активной операции с виджетом.</summary>
public enum WidgetInteractionState
{
    Idle,
    Dragging,
    Resizing
}

/// <summary>
/// Глобальная координация операций перетаскивания/изменения размера.
/// Одновременно может существовать ровно одна операция (один виджет),
/// что исключает «залипшие» состояния при потере мыши, Escape,
/// закрытии окна и выходе из режима редактирования.
/// </summary>
public static class WidgetInteraction
{
    public static WidgetInteractionState State { get; private set; } =
        WidgetInteractionState.Idle;

    public static WidgetWindow? ActiveWindow { get; private set; }

    /// <summary>Захват мыши удержан одним из виджетов.</summary>
    public static bool MouseCaptured { get; private set; }

    /// <summary>Имя активного виджета для диагностики.</summary>
    public static string? ActiveWidgetName =>
        ActiveWindow?.Instance.Name;

    /// <summary>
    /// Начать операцию. false — уже идёт другая операция (другой виджет
    /// или другой тип операции): начинать нельзя.
    /// </summary>
    public static bool TryBegin(WidgetWindow window,
        WidgetInteractionState state)
    {
        if (window is null) return false;

        if (State == WidgetInteractionState.Idle)
        {
            State = state;
            ActiveWindow = window;
            return true;
        }

        // Повторный begin того же окна в том же состоянии допустим
        // (например, несколько thumb-ов одного окна).
        return ReferenceEquals(ActiveWindow, window) && State == state;
    }

    /// <summary>
    /// Завершить операцию (идемпотентно). window == null — завершить
    /// что угодно (аварийная команда).
    /// </summary>
    public static void End(WidgetWindow? window, bool saveLayout)
    {
        var active = ActiveWindow;
        if (active is null)
        {
            State = WidgetInteractionState.Idle;
            return;
        }

        if (window is not null && !ReferenceEquals(active, window))
            return; // чужую операцию не трогаем

        active.FinishInteraction(saveLayout);
    }

    /// <summary>Аварийный сброс: завершить операцию и освободить мышь.</summary>
    public static void ForceEnd() => End(null, true);

    /// <summary>Вызывается окном-владельцем по завершении операции.</summary>
    internal static void Clear(WidgetWindow window)
    {
        if (!ReferenceEquals(ActiveWindow, window)) return;
        ActiveWindow = null;
        State = WidgetInteractionState.Idle;
        MouseCaptured = false;
    }

    /// <summary>Вызывается окном при захвате/освобождении мыши.</summary>
    internal static void ReportCapture(bool captured) =>
        MouseCaptured = captured;
}
