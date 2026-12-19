using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusDesktop.Models;

namespace NexusDesktop.Widgets;

public class LaunchItem
{
    public string Path { get; set; } = "";
    public string Label { get; set; } = "";
}

public class QuickLaunchWidgetViewModel : WidgetViewModelBase
{
    public QuickLaunchWidgetViewModel(WidgetInstance instance) : base(instance) { }

    public int Columns => Math.Clamp(Opt("columns", 4), 1, 8);

    public List<LaunchItem> Items
    {
        get
        {
            try
            {
                var raw = Opt("items", "[]");
                var list = JsonSerializer.Deserialize<List<LaunchItem>>(raw,
                    JsonDefaults.Options);
                return list ?? new List<LaunchItem>();
            }
            catch
            {
                return new List<LaunchItem>();
            }
        }
    }

    public void SaveItems(List<LaunchItem> items)
    {
        SetOpt("items", JsonSerializer.Serialize(items, JsonDefaults.Options));
        App.Settings?.Save();
    }

    public void Open(LaunchItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Path)) return;

        try
        {
            Process.Start(new ProcessStartInfo(item.Path)
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Не удалось открыть «{item.Label}»:\n{ex.Message}",
                "NEXUS", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public void AddPath(string path)
    {
        var items = Items;
        if (items.Any(i => string.Equals(i.Path, path,
                StringComparison.OrdinalIgnoreCase)))
            return;

        items.Add(new LaunchItem
        {
            Path = path,
            Label = DeriveLabel(path)
        });

        SaveItems(items);
        NotifyOptionsChanged();
    }

    public void Remove(LaunchItem item)
    {
        var items = Items;
        items.RemoveAll(i => ReferenceEquals(i, item) ||
            i.Path == item.Path && i.Label == item.Label);
        SaveItems(items);
        NotifyOptionsChanged();
    }

    public void Move(LaunchItem item, int delta)
    {
        var items = Items;
        int index = items.FindIndex(i =>
            i.Path == item.Path && i.Label == item.Label);
        int target = index + delta;

        if (index < 0 || target < 0 || target >= items.Count) return;

        (items[index], items[target]) = (items[target], items[index]);
        SaveItems(items);
        NotifyOptionsChanged();
    }

    public void SetColumns(int columns)
    {
        SetOpt("columns", Math.Clamp(columns, 1, 8));
        App.Settings?.Save();
        NotifyOptionsChanged();
    }

    private static string DeriveLabel(string path)
    {
        try
        {
            if (Uri.TryCreate(path, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                return uri.Host;

            var name = Path.GetFileNameWithoutExtension(path);
            return string.IsNullOrWhiteSpace(name) ? path : name;
        }
        catch
        {
            return path;
        }
    }

    public static ImageSource? IconFor(string path)
    {
        try
        {
            if (Uri.TryCreate(path, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                return LoadPackIcon();

            if (File.Exists(path))
            {
                var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (icon is not null)
                {
                    var handle = icon.Handle;
                    var source = Imaging.CreateBitmapSourceFromHIcon(
                        handle, Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    source.Freeze();
                    return source;
                }
            }
        }
        catch { }

        return LoadPackIcon();
    }

    private static ImageSource? LoadPackIcon()
    {
        try
        {
            var stream = Application.GetResourceStream(
                new Uri("pack://application:,,,/Assets/LogoSmall.png",
                    UriKind.Absolute));
            if (stream is null) return null;

            var image = new BitmapImage();
            image.BeginInit();
            image.StreamSource = stream.Stream;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }
}

public sealed class QuickLaunchWidgetView : UserControl
{
    private readonly QuickLaunchWidgetViewModel _vm;
    private readonly UniformGrid _grid;

    public QuickLaunchWidgetView(WidgetInstance instance)
    {
        _vm = new QuickLaunchWidgetViewModel(instance);
        DataContext = _vm;

        Background = Brushes.Transparent;
        Padding = new Thickness(8);

        _grid = new UniformGrid();
        BuildItems();

        var header = new TextBlock
        {
            Text = "ЗАПУСК",
            FontSize = 9.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = _vm.AccentBrush,
            Margin = new Thickness(6, 2, 6, 6)
        };

        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        root.Children.Add(_grid);
        Content = root;

        AllowDrop = true;
        Drop += (_, e) =>
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
                e.Data.GetData(DataFormats.FileDrop) is string[] files)
            {
                foreach (var file in files)
                    _vm.AddPath(file);
                BuildItems();
                e.Handled = true;
            }
            else if (e.Data.GetDataPresent(DataFormats.Text) &&
                     e.Data.GetData(DataFormats.Text) is string text &&
                     Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) &&
                     (uri.Scheme == Uri.UriSchemeHttp ||
                      uri.Scheme == Uri.UriSchemeHttps))
            {
                _vm.AddPath(uri.ToString());
                BuildItems();
                e.Handled = true;
            }
        };

        _vm.OptionsChanged += BuildItems;
        Unloaded += (_, _) => { };
    }

    private void BuildItems()
    {
        _grid.Columns = _vm.Columns;
        _grid.Children.Clear();

        foreach (var item in _vm.Items)
        {
            _grid.Children.Add(CreateButton(item));
        }
    }

    private UIElement CreateButton(LaunchItem item)
    {
        var image = new Image
        {
            Source = QuickLaunchWidgetViewModel.IconFor(item.Path),
            Width = 24,
            Height = 24,
            Stretch = Stretch.Uniform
        };

        var label = new TextBlock
        {
            Text = item.Label,
            FontSize = 10.5,
            Foreground = _vm.TextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0)
        };

        var stack = new StackPanel
        {
            Margin = new Thickness(4),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        stack.Children.Add(image);
        stack.Children.Add(label);

        var button = new Button
        {
            Content = stack,
            Background = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            Margin = new Thickness(2),
            Padding = new Thickness(4, 8, 4, 8),
            ToolTip = item.Path
        };

        button.Click += (_, _) => _vm.Open(item);

        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem
        {
            Header = "Открыть"
        });
        ((MenuItem)menu.Items[0]!).Click += (_, _) => _vm.Open(item);

        var left = new MenuItem { Header = "Переместить влево" };
        left.Click += (_, _) => { _vm.Move(item, -1); BuildItems(); };
        menu.Items.Add(left);

        var right = new MenuItem { Header = "Переместить вправо" };
        right.Click += (_, _) => { _vm.Move(item, 1); BuildItems(); };
        menu.Items.Add(right);

        menu.Items.Add(new Separator());

        var remove = new MenuItem { Header = "Удалить" };
        remove.Click += (_, _) => { _vm.Remove(item); BuildItems(); };
        menu.Items.Add(remove);

        button.ContextMenu = menu;

        return button;
    }
}
