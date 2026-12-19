using System;
using NexusDesktop.Models;
using NexusDesktop.Services;
using NexusDesktop.ViewModels;
using Xunit;

namespace NexusDesktop.Tests;

public class HotkeyParserTests
{
    [Theory]
    [InlineData("Ctrl+Alt+E", HotkeyParser.ModControl | HotkeyParser.ModAlt, (int)'E')]
    [InlineData("Ctrl+Shift+K", HotkeyParser.ModControl | HotkeyParser.ModShift, (int)'K')]
    [InlineData("Win+F12", HotkeyParser.ModWin, 0x7B)]
    [InlineData("Alt+Space", HotkeyParser.ModAlt, 0x20)]
    public void TryParse_ValidBindings_Succeeds(string text,
        int expectedModifiers, int expectedVk)
    {
        Assert.True(HotkeyParser.TryParse(text, out int modifiers, out int vk));
        Assert.Equal(expectedModifiers, modifiers);
        Assert.Equal(expectedVk, vk);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Bogus+Q")]
    [InlineData("Ctrl+Alt+NotAKey")]
    public void TryParse_InvalidBindings_Fails(string text)
    {
        Assert.False(HotkeyParser.TryParse(text, out _, out _));
    }

    [Fact]
    public void Format_RoundTrips()
    {
        Assert.True(HotkeyParser.TryParse("Ctrl+Alt+S",
            out int modifiers, out int vk));
        Assert.Equal("Ctrl+Alt+S", HotkeyParser.Format(modifiers, vk));
    }
}

public class MediaNamesTests
{
    [Theory]
    [InlineData("Spotify.exe", "Spotify")]
    [InlineData("Google Chrome", "Google Chrome")]
    [InlineData("chrome.exe", "Google Chrome")]
    [InlineData("msedge.exe", "Microsoft Edge")]
    [InlineData("", "Медиаплеер")]
    [InlineData(null, "Медиаплеер")]
    public void FriendlyName_MapsKnownApplications(string? input,
        string expected)
    {
        Assert.Equal(expected, MediaNames.FriendlyName(input));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(65, "1:05")]
    [InlineData(3725, "1:02:05")]
    public void FormatTime_FormatsCorrectly(int seconds, string expected)
    {
        Assert.Equal(expected,
            MediaNames.FormatTime(TimeSpan.FromSeconds(seconds)));
    }
}

public class GeometryHelperTests
{
    [Fact]
    public void ClampToArea_KeepsRectangleInside()
    {
        var (x, y) = GeometryHelper.ClampToArea(
            -100, -100, 50, 50, 0, 0, 1000, 800);
        Assert.Equal(0, x, 3);
        Assert.Equal(0, y, 3);

        (x, y) = GeometryHelper.ClampToArea(
            990, 790, 50, 50, 0, 0, 1000, 800);
        Assert.Equal(950, x, 3);
        Assert.Equal(750, y, 3);
    }

    [Fact]
    public void IsOutsideArea_DetectsOffscreenWidgets()
    {
        Assert.True(GeometryHelper.IsOutsideArea(
            -500, -500, 100, 100, 0, 0, 1000, 800));
        Assert.False(GeometryHelper.IsOutsideArea(
            100, 100, 100, 100, 0, 0, 1000, 800));
    }

    [Fact]
    public void Snap_RoundsToGrid()
    {
        Assert.Equal(16, GeometryHelper.Snap(13, 8));
        Assert.Equal(16, GeometryHelper.Snap(19, 8));
        Assert.Equal(0, GeometryHelper.Snap(3, 8));
        Assert.Equal(13, GeometryHelper.Snap(13, 0));
    }
}

public class TaskbarLayoutTests
{
    private static TaskbarInfo Bar(int left, int top, int right, int bottom) =>
        new(left, top, right, bottom, false, true);

    [Fact]
    public void LayoutMiniPlayer_PlacesAfterLeftOffset()
    {
        var layout = TaskbarService.LayoutMiniPlayer(
            Bar(0, 860, 1440, 900), trayLeft: 1200,
            offsetX: 135, offsetY: 0,
            width: 340, height: 44,
            dpiScale: 1.0, compact: false);

        Assert.NotNull(layout);
        Assert.Equal(135, layout!.Value.X, 1);
        Assert.Equal(340, layout.Value.W, 1);
        // height clamped to the 40px taskbar and vertically centred
        Assert.Equal(860, layout.Value.Y, 1);
    }

    [Fact]
    public void LayoutMiniPlayer_ClampsBeforeTray()
    {
        var layout = TaskbarService.LayoutMiniPlayer(
            Bar(0, 860, 1440, 900), trayLeft: 400,
            offsetX: 135, offsetY: 0,
            width: 340, height: 44,
            dpiScale: 1.0, compact: false);

        Assert.NotNull(layout);
        Assert.True(layout!.Value.X >= 0);
        Assert.True(layout.Value.X + layout.Value.W <= 400 - 8 + 0.5);
    }

    [Fact]
    public void LayoutMiniPlayer_ReturnsNull_WhenNoSpace()
    {
        var layout = TaskbarService.LayoutMiniPlayer(
            Bar(0, 860, 1440, 900), trayLeft: 220,
            offsetX: 135, offsetY: 0,
            width: 340, height: 44,
            dpiScale: 1.0, compact: false);

        Assert.Null(layout);
    }

    [Fact]
    public void LayoutMiniPlayer_HandlesDpiScaling()
    {
        var layout = TaskbarService.LayoutMiniPlayer(
            Bar(0, 1440, 2304, 1504), trayLeft: null,
            offsetX: 135, offsetY: 0,
            width: 340, height: 44,
            dpiScale: 1.5, compact: false);

        Assert.NotNull(layout);
        // 340 DIP at 150% = 510 physical px, offset 135 DIP = 202.5 px
        Assert.Equal(510, layout!.Value.W, 1);
        Assert.Equal(135 * 1.5, layout.Value.X, 1);
    }
}

public class WidgetInstanceTests
{
    [Fact]
    public void Clone_CreatesNewIdAndCopiesOptions()
    {
        var source = new WidgetInstance
        {
            Type = WidgetTypes.Clock,
            Name = "Исходный",
            X = 42
        };
        source.Options.Set("showSeconds", true);

        var copy = source.Clone();

        Assert.NotEqual(source.Id, copy.Id);
        Assert.Equal(source.Name, copy.Name);
        Assert.Equal(source.X, copy.X);
        Assert.True(copy.Options.Get("showSeconds", false));
    }
}

public class UpdateCheckTests
{
    [Theory]
    [InlineData("0.3.0", "0.2.0", true)]
    [InlineData("0.2.1", "0.2.0", true)]
    [InlineData("0.2.0", "0.2.0", false)]
    [InlineData("0.1.9", "0.2.0", false)]
    [InlineData("1.0.0", "0.2.0", true)]
    public void IsNewer_ComparesVersions(string candidate,
        string current, bool expected)
    {
        Assert.Equal(expected, UpdatesViewModel.IsNewer(candidate, current));
    }
}

public class ProfileTests
{
    [Fact]
    public void Clone_ProducesIndependentCopy()
    {
        var profile = new ProfileModel { Name = "Тест" };
        profile.Widgets.Add(new WidgetInstance
        {
            Type = WidgetTypes.Music,
            Name = "Музыка"
        });

        var json = System.Text.Json.JsonSerializer.Serialize(profile,
            JsonDefaults.Options);
        var copy = System.Text.Json.JsonSerializer
            .Deserialize<ProfileModel>(json, JsonDefaults.Options)!;

        Assert.Equal("Тест", copy.Name);
        Assert.Single(copy.Widgets);
        Assert.NotEqual(profile.Widgets[0].Id, copy.Widgets[0].Id);
    }
}
