using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using NexusDesktop.Models;

namespace NexusDesktop.Widgets;

public class NotesWidgetViewModel : WidgetViewModelBase
{
    private readonly DispatcherTimer _saveTimer;
    private string _pending;

    public NotesWidgetViewModel(WidgetInstance instance) : base(instance)
    {
        _pending = Text;
        _saveTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(400)
        };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            Persist();
        };
    }

    public string NoteTitle => Opt("title", "Заметка");
    public string Text => Opt("text", "");

    public void SetText(string value)
    {
        _pending = value;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void SetTitle(string value)
    {
        SetOpt("title", value);
        App.Settings?.Save();
    }

    private void Persist()
    {
        if (string.Equals(_pending, Text, StringComparison.Ordinal)) return;
        SetOpt("text", _pending);
        App.Settings?.Save();
    }

    public void Flush()
    {
        _saveTimer.Stop();
        Persist();
    }
}

public sealed class NotesWidgetView : UserControl
{
    private readonly NotesWidgetViewModel _vm;
    private readonly TextBox _box;
    private readonly TextBlock _title;

    public NotesWidgetView(WidgetInstance instance)
    {
        _vm = new NotesWidgetViewModel(instance);
        DataContext = _vm;

        Background = Brushes.Transparent;
        Padding = new Thickness(10);

        _title = new TextBlock
        {
            Text = _vm.NoteTitle,
            FontSize = Math.Max(10, instance.FontSize),
            FontWeight = FontWeights.SemiBold,
            Foreground = _vm.AccentBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(4, 2, 4, 6)
        };

        _box = new TextBox
        {
            Text = _vm.Text,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontSize = Math.Max(10, instance.FontSize * 0.95),
            Foreground = _vm.TextBrush,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CaretBrush = _vm.AccentBrush,
            SelectionBrush = _vm.AccentBrush,
            Padding = new Thickness(4)
        };

        _box.TextChanged += (_, _) => _vm.SetText(_box.Text);

        var titleEdit = new TextBox
        {
            Text = _vm.NoteTitle,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = _vm.TextBrush,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0, 0, 0, 1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            Padding = new Thickness(4, 0, 4, 3),
            Margin = new Thickness(4, 2, 4, 0)
        };
        titleEdit.TextChanged += (_, _) => _vm.SetTitle(titleEdit.Text);

        var root = new DockPanel();
        DockPanel.SetDock(titleEdit, Dock.Top);
        root.Children.Add(titleEdit);
        root.Children.Add(_box);

        Content = root;

        Unloaded += (_, _) => _vm.Flush();
        _vm.OptionsChanged += () =>
        {
            if (_box.Text != _vm.Text)
                _box.Text = _vm.Text;
            _title.Text = _vm.NoteTitle;
        };
    }
}
