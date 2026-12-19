using System;
using System.Collections.Generic;

namespace NexusDesktop.Models;

public class MediaSnapshot
{
    public static readonly MediaSnapshot Empty = new();

    public bool HasSession { get; set; }
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Album { get; set; } = "";
    public string AppId { get; set; } = "";
    public string AppName { get; set; } = "";
    public bool IsPlaying { get; set; }
    public TimeSpan Position { get; set; }
    public TimeSpan Duration { get; set; }
    public bool TimelineSupported { get; set; }
    public string? CoverPath { get; set; }
    public bool CanGoPrevious { get; set; }
    public bool CanGoNext { get; set; }
    public bool CanTogglePlayPause { get; set; }
    public bool CanSeek { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public MediaSnapshot Clone() => (MediaSnapshot)MemberwiseClone();
}

public class MediaSessionInfo
{
    public string Id { get; set; } = "";
    public string AppId { get; set; } = "";
    public string AppName { get; set; } = "";
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public bool IsPlaying { get; set; }
}

public class AudioDeviceModel
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;

    public override string ToString() => Name;
}

public class ToastMessage
{
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
}

/// <summary>Maps raw application ids to human friendly names.</summary>
public static class MediaNames
{
    private static readonly (string Needle, string Name)[] Known =
    {
        ("spotify", "Spotify"),
        ("yandexmusic", "Яндекс Музыка"),
        ("яндекс", "Яндекс Музыка"),
        ("yandex", "Яндекс Музыка"),
        ("vkmusic", "VK Музыка"),
        ("vk_music", "VK Музыка"),
        ("mymusic", "VK Музыка"),
        ("chrome", "Google Chrome"),
        ("msedge", "Microsoft Edge"),
        ("firefox", "Mozilla Firefox"),
        ("opera", "Opera"),
        ("aimp", "AIMP"),
        ("winamp", "Winamp"),
        ("vlc", "VLC"),
        ("musicbee", "MusicBee"),
        ("foobox", "foobar2000"),
        ("foobar", "foobar2000"),
        ("itunes", "Apple Music"),
        ("musicapp", "Музыка Windows"),
        ("zune", "Музыка Windows"),
        ("applewebcontent", "Apple Music"),
    };

    /// <summary>
    /// Converts a raw AUMID such as "Spotify.exe" or a browser id
    /// into a readable application name.
    /// </summary>
    public static string FriendlyName(string? appId)
    {
        if (string.IsNullOrWhiteSpace(appId)) return "Медиаплеер";

        var id = appId.Trim();

        foreach (var (needle, name) in Known)
            if (id.Contains(needle, StringComparison.OrdinalIgnoreCase))
                return name;

        var file = id;
        int sep = file.IndexOfAny(new[] { '!', '_' });
        // AUMIDs look like "PackageFamilyName!AppId" or "app.exe"
        int bang = file.IndexOf('!');
        if (bang > 0) file = file[(bang + 1)..];

        if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            file = file[..^4];

        if (string.IsNullOrWhiteSpace(file)) return "Медиаплеер";

        // "MyApp" -> "My app"-ish: keep readable casing
        return char.ToUpperInvariant(file[0]) + file[1..];
    }

    public static string FormatTime(TimeSpan value)
    {
        if (value < TimeSpan.Zero) value = TimeSpan.Zero;
        return value.TotalHours >= 1
            ? value.ToString(@"h\:mm\:ss")
            : value.ToString(@"m\:ss");
    }
}
