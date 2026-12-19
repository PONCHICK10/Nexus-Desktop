using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusDesktop.Models;
using NexusDesktop.Services;
using NexusDesktop.ViewModels;

namespace NexusDesktop.Widgets;

public class MusicWidgetViewModel : WidgetViewModelBase
{
    private string? _coverPath;
    private ImageSource? _cover;

    public MusicWidgetViewModel(WidgetInstance instance) : base(instance)
    {
        RefreshFrom(App.Media?.Current ?? MediaSnapshot.Empty);

        PlayPause = new AsyncRelayCommand(() =>
            App.Media?.TogglePlayPauseAsync() ?? System.Threading.Tasks.Task.CompletedTask);
        Next = new AsyncRelayCommand(() =>
            App.Media?.NextAsync() ?? System.Threading.Tasks.Task.CompletedTask);
        Previous = new AsyncRelayCommand(() =>
            App.Media?.PreviousAsync() ?? System.Threading.Tasks.Task.CompletedTask);
    }

    public ICommand PlayPause { get; }
    public ICommand Next { get; }
    public ICommand Previous { get; }

    public MediaSnapshot Snapshot { get; private set; } = MediaSnapshot.Empty;

    public bool HasSession => Snapshot.HasSession;
    public string Title => Snapshot.HasSession
        ? Snapshot.Title : "Ничего не играет";
    public string Artist => Snapshot.HasSession
        ? (string.IsNullOrWhiteSpace(Snapshot.Artist)
            ? Snapshot.AppName : Snapshot.Artist)
        : "Запустите музыкальный плеер";
    public string Source => Snapshot.AppName;
    public bool IsPlaying => Snapshot.IsPlaying;
    public bool CanPrev => Snapshot.CanGoPrevious;
    public bool CanNext => Snapshot.CanGoNext;
    public bool CanToggle => Snapshot.CanTogglePlayPause;
    public bool ShowProgress => Snapshot.TimelineSupported && Snapshot.Duration > TimeSpan.Zero;
    public double Progress => Snapshot.Duration > TimeSpan.Zero
        ? Snapshot.Position.TotalSeconds / Snapshot.Duration.TotalSeconds * 100
        : 0;

    public ImageSource? Cover => _cover;

    private void OnMediaChanged(MediaSnapshot snapshot)
    {
        RefreshFrom(snapshot);
        NotifyOptionsChanged();
    }

    private void RefreshFrom(MediaSnapshot snapshot)
    {
        Snapshot = snapshot;
        OnPropertyChanged(nameof(HasSession));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Artist));
        OnPropertyChanged(nameof(Source));
        OnPropertyChanged(nameof(IsPlaying));
        OnPropertyChanged(nameof(CanPrev));
        OnPropertyChanged(nameof(CanNext));
        OnPropertyChanged(nameof(CanToggle));
        OnPropertyChanged(nameof(ShowProgress));
        OnPropertyChanged(nameof(Progress));

        _ = LoadCoverAsync(snapshot.CoverPath);
    }

    private async System.Threading.Tasks.Task LoadCoverAsync(string? path)
    {
        if (path == _coverPath) return;
        _coverPath = path;

        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                _cover = null;
                OnPropertyChanged(nameof(Cover));
                return;
            }

            byte[] bytes = await File.ReadAllBytesAsync(path);

            using var stream = new MemoryStream(bytes);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();

            if (path != _coverPath) return; // track changed meanwhile

            _cover = image;
            OnPropertyChanged(nameof(Cover));
        }
        catch
        {
            _cover = null;
            OnPropertyChanged(nameof(Cover));
        }
    }

    /// <summary>Subscribes to media events (call from view Loaded).</summary>
    public void Attach()
    {
        if (App.Media is null) return;
        App.Media.MediaChanged -= OnMediaChanged;
        App.Media.MediaChanged += OnMediaChanged;
        RefreshFrom(App.Media.Current);
    }

    /// <summary>Unsubscribes (call from view Unloaded).</summary>
    public void Detach()
    {
        if (App.Media is not null)
            App.Media.MediaChanged -= OnMediaChanged;
    }
}

public sealed class MusicWidgetView : UserControl
{
    private readonly MusicWidgetViewModel _vm;

    public MusicWidgetView(WidgetInstance instance)
    {
        _vm = new MusicWidgetViewModel(instance);
        DataContext = _vm;

        Background = Brushes.Transparent;
        Padding = new Thickness(12);

        var accentBrush = _vm.AccentBrush;

        var cover = new Border
        {
            Width = 52,
            Height = 52,
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x2C)),
            ClipToBounds = true
        };

        var coverImage = new Image
        {
            Stretch = Stretch.UniformToFill,
            Visibility = Visibility.Collapsed
        };
        cover.Child = coverImage;

        var title = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
            FontSize = Math.Max(12, instance.FontSize),
            FontWeight = FontWeights.SemiBold,
            Foreground = _vm.TextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Bottom
        };

        var artist = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI"),
            FontSize = Math.Max(10, instance.FontSize * 0.85),
            Foreground = new SolidColorBrush(_vm.TextColor) { Opacity = 0.7 },
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 0, 0)
        };

        var meta = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        meta.Children.Add(title);
        meta.Children.Add(artist);

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(cover, 0);
        Grid.SetColumn(meta, 1);
        header.Children.Add(cover);
        header.Children.Add(meta);

        var progress = new ProgressBar
        {
            Height = 4,
            Maximum = 100,
            Style = (Style)Application.Current.FindResource("Progress.Thin"),
            Margin = new Thickness(0, 8, 0, 0),
            Visibility = Visibility.Collapsed
        };

        var prev = MediaButton("◀", _vm.Previous);
        var play = MediaButton("▶", _vm.PlayPause, accent: true);
        var next = MediaButton("▶▶", _vm.Next);

        var controls = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0)
        };
        controls.Children.Add(prev);
        controls.Children.Add(play);
        controls.Children.Add(next);

        var root = new StackPanel();
        root.Children.Add(header);
        root.Children.Add(progress);
        root.Children.Add(controls);
        Content = root;

        Loaded += (_, _) => _vm.Attach();
        Unloaded += (_, _) => _vm.Detach();

        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MusicWidgetViewModel.Cover))
            {
                if (_vm.Cover is not null)
                {
                    coverImage.Source = _vm.Cover;
                    coverImage.Visibility = Visibility.Visible;
                }
                else
                {
                    coverImage.Visibility = Visibility.Collapsed;
                }
            }

            if (e.PropertyName is nameof(MusicWidgetViewModel.Title)
                or nameof(MusicWidgetViewModel.Artist))
            {
                title.Text = _vm.Title;
                artist.Text = _vm.Artist;
            }

            if (e.PropertyName is nameof(MusicWidgetViewModel.ShowProgress)
                or nameof(MusicWidgetViewModel.Progress))
            {
                progress.Visibility = _vm.ShowProgress
                    ? Visibility.Visible : Visibility.Collapsed;
                progress.Value = _vm.Progress;
            }

            if (e.PropertyName is nameof(MusicWidgetViewModel.CanPrev))
                prev.IsEnabled = _vm.CanPrev;

            if (e.PropertyName is nameof(MusicWidgetViewModel.CanNext))
                next.IsEnabled = _vm.CanNext;

            if (e.PropertyName is nameof(MusicWidgetViewModel.CanToggle))
                play.IsEnabled = _vm.CanToggle;

            if (e.PropertyName is nameof(MusicWidgetViewModel.IsPlaying))
                play.Content = _vm.IsPlaying ? "❚❚" : "▶";
        };

        // initial paint
        title.Text = _vm.Title;
        artist.Text = _vm.Artist;
        prev.IsEnabled = _vm.CanPrev;
        next.IsEnabled = _vm.CanNext;
        play.IsEnabled = _vm.CanToggle;
        play.Content = _vm.IsPlaying ? "❚❚" : "▶";
        progress.Visibility = _vm.ShowProgress
            ? Visibility.Visible : Visibility.Collapsed;
        progress.Value = _vm.Progress;

        if (_vm.Cover is not null)
        {
            coverImage.Source = _vm.Cover;
            coverImage.Visibility = Visibility.Visible;
        }
    }

    private Button MediaButton(string glyph, ICommand command,
        bool accent = false)
    {
        return new Button
        {
            Content = glyph,
            Width = 44,
            Height = 32,
            Margin = new Thickness(4, 0, 4, 0),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            // Акцентная кнопка: цвет акцента виджета/темы и
            // контрастный к нему текст (ранее — жёсткий красный).
            Foreground = accent ? _vm.AccentForegroundBrush : Brushes.White,
            Background = accent
                ? _vm.AccentBrush
                : new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x3B)),
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            Command = command
        };
    }
}
