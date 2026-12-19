using System;
using NexusDesktop.Models;

namespace NexusDesktop.ViewModels;

public class TaskbarViewModel : ViewModelBase
{
    private MiniPlayerSettings Settings => App.Settings.Current.MiniPlayer;

    public TaskbarViewModel()
    {
        Reset = new RelayCommand(() =>
        {
            Settings.Reset();
            App.Settings.Save();
            App.RefreshOverlay();
            RaiseAll();
        });

        ToggleTestPreview = new RelayCommand(() =>
        {
            NexusDesktop.Views.TaskbarOverlayWindow.SetPreviewMode(
                !NexusDesktop.Views.TaskbarOverlayWindow.PreviewMode);
            OnPropertyChanged(nameof(TestPreviewLabel));
        });
    }

    /// <summary>
    /// «Показать тестовый плеер»: явно обозначенный предпросмотр —
    /// проверка позиции, размеров и кликабельности без медиасессии.
    /// </summary>
    public RelayCommand ToggleTestPreview { get; }

    public string TestPreviewLabel =>
        NexusDesktop.Views.TaskbarOverlayWindow.PreviewMode
            ? "Скрыть тестовый плеер"
            : "Показать тестовый плеер";

    public string Heading => "Панель задач";
    public string Subheading =>
        "Прозрачный мини-плеер поверх стандартной панели задач Windows 11";
    public string Note =>
        "Оверлей не создаёт значок на панели задач, не появляется в Alt+Tab " +
        "и не забирает фокус. При нехватке места он переходит в компактный " +
        "режим или скрывается, не перекрывая системные элементы.";

    public bool Enabled
    {
        get => Settings.Enabled;
        set { Settings.Enabled = value; Changed(); }
    }

    public double OffsetX
    {
        get => Settings.OffsetX;
        set { Settings.OffsetX = Math.Clamp(value, -2000, 4000); Changed(); }
    }

    public double OffsetY
    {
        get => Settings.OffsetY;
        set { Settings.OffsetY = Math.Clamp(value, -100, 100); Changed(); }
    }

    public double Width
    {
        get => Settings.Width;
        set { Settings.Width = Math.Clamp(value, 200, 800); Changed(); }
    }

    public double Height
    {
        get => Settings.Height;
        set { Settings.Height = Math.Clamp(value, 32, 120); Changed(); }
    }

    public double CoverSize
    {
        get => Settings.CoverSize;
        set { Settings.CoverSize = Math.Clamp(value, 16, 96); Changed(); }
    }

    public double FontSize
    {
        get => Settings.FontSize;
        set { Settings.FontSize = Math.Clamp(value, 9, 24); Changed(); }
    }

    public bool ShowArtist
    {
        get => Settings.ShowArtist;
        set { Settings.ShowArtist = value; Changed(); }
    }

    public bool ShowCover
    {
        get => Settings.ShowCover;
        set { Settings.ShowCover = value; Changed(); }
    }

    public bool ShowButtons
    {
        get => Settings.ShowButtons;
        set { Settings.ShowButtons = value; Changed(); }
    }

    public bool ShowProgress
    {
        get => Settings.ShowProgress;
        set { Settings.ShowProgress = value; Changed(); }
    }

    public bool Marquee
    {
        get => Settings.Marquee;
        set { Settings.Marquee = value; Changed(); }
    }

    public bool HideWhenNoMusic
    {
        get => Settings.HideWhenNoMusic;
        set { Settings.HideWhenNoMusic = value; Changed(); }
    }

    public int HideAfterPauseSeconds
    {
        get => Settings.HideAfterPauseSeconds;
        set { Settings.HideAfterPauseSeconds = Math.Clamp(value, 0, 3600); Changed(); }
    }

    public bool CompactMode
    {
        get => Settings.CompactMode;
        set { Settings.CompactMode = value; Changed(); }
    }

    public RelayCommand Reset { get; }

    public string TaskbarInfo
    {
        get
        {
            var info = Services.TaskbarService.GetInfo();
            return info.Valid
                ? $"Панель задач: {info.Width}×{info.Height} px, " +
                  $"верх {info.Top}{(info.AutoHide ? ", автоскрытие" : "")}"
                : "Панель задач не найдена";
        }
    }

    private void Changed()
    {
        App.Settings.Save();
        App.RefreshOverlay();
        RaiseAll();
    }

    private void RaiseAll()
    {
        OnPropertyChanged(nameof(Enabled));
        OnPropertyChanged(nameof(OffsetX));
        OnPropertyChanged(nameof(OffsetY));
        OnPropertyChanged(nameof(Width));
        OnPropertyChanged(nameof(Height));
        OnPropertyChanged(nameof(CoverSize));
        OnPropertyChanged(nameof(FontSize));
        OnPropertyChanged(nameof(ShowArtist));
        OnPropertyChanged(nameof(ShowCover));
        OnPropertyChanged(nameof(ShowButtons));
        OnPropertyChanged(nameof(ShowProgress));
        OnPropertyChanged(nameof(Marquee));
        OnPropertyChanged(nameof(HideWhenNoMusic));
        OnPropertyChanged(nameof(HideAfterPauseSeconds));
        OnPropertyChanged(nameof(CompactMode));
        OnPropertyChanged(nameof(TaskbarInfo));
    }

    public void Attach() => RaiseAll();
    public void Detach() { }
}
