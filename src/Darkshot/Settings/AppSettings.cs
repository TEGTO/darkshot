using Darkshot.Annotations;
using Darkshot.App;

namespace Darkshot.Settings;

internal enum ImageFormat
{
    Png,
    Jpeg,
    Bmp,
}

// Everything the Options dialog edits, plus a few remembered values. Defaults are the PRD's (§4.8).
// Autostart is not here: the HKCU Run key is its only record, so the two can never disagree.
internal sealed record AppSettings
{
    public const int MinJpegQuality = 0;
    public const int MaxJpegQuality = 100;
    public const int MinLoupeZoom = 2;
    public const int MaxLoupeZoom = 16;
    public const int MinLoupeSize = Overlay.OverlayMetrics.MinLoupeSide;
    public const int MaxLoupeSize = 300;
    public const string DefaultFileNamePattern = "Screenshot_{yyyy}-{MM}-{dd}_{HH}-{mm}-{ss}";

    public static string DefaultSaveFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Darkshot");

    public ImageFormat Format { get; init; } = ImageFormat.Png;

    public int JpegQuality { get; init; } = 90;

    public string SaveFolder { get; init; } = DefaultSaveFolder;

    public string FileNamePattern { get; init; } = DefaultFileNamePattern;

    public bool AutoSaveOnCopy { get; init; }

    public bool IncludeCursor { get; init; }

    public bool FullscreenAllMonitors { get; init; }

    // Hotkeys as text ("Shift+PrintScreen"); empty means the action has no hotkey.
    public string RegionHotkey { get; init; } = Default(AppCommand.CaptureRegion);

    public string FullscreenHotkey { get; init; } = Default(AppCommand.CaptureFullscreen);

    public string WindowHotkey { get; init; } = Default(AppCommand.CaptureWindow);

    public string RepeatHotkey { get; init; } = Default(AppCommand.RepeatRegion);

    // Magnifier: physical pixels per screen pixel, and the view's side in pixels.
    public bool ShowLoupe { get; init; } = true;

    public int LoupeZoom { get; init; } = 8;

    public int LoupeSize { get; init; } = 120;

    public uint AnnotationColor { get; init; } = 0xFF3B30;

    public int AnnotationWidth { get; init; } = 3;

    // The Snipping Tool hint is shown once, not on every start (FR-H4).
    public bool SnippingHintShown { get; init; }

    public IReadOnlyDictionary<AppCommand, Hotkey> Hotkeys()
    {
        var bindings = new Dictionary<AppCommand, Hotkey>();
        foreach (var (command, text) in HotkeyTexts())
        {
            if (Hotkey.TryParse(text, out var hotkey))
            {
                bindings[command] = hotkey.Value;
            }
        }

        return bindings;
    }

    public AppSettings WithHotkeys(IReadOnlyDictionary<AppCommand, Hotkey> bindings)
    {
        string Text(AppCommand command) => bindings.TryGetValue(command, out var hotkey) ? hotkey.ToString() : string.Empty;
        return this with
        {
            RegionHotkey = Text(AppCommand.CaptureRegion),
            FullscreenHotkey = Text(AppCommand.CaptureFullscreen),
            WindowHotkey = Text(AppCommand.CaptureWindow),
            RepeatHotkey = Text(AppCommand.RepeatRegion),
        };
    }

    // A hand-edited or older file may hold anything; out-of-range values fall back rather than break captures.
    public AppSettings Normalized()
    {
        var defaults = new AppSettings();
        static string ValidHotkey(string? text, string fallback) =>
            text is not null && (text.Length == 0 || Hotkey.TryParse(text, out _)) ? text : fallback;

        return this with
        {
            Format = Enum.IsDefined(Format) ? Format : defaults.Format,
            JpegQuality = Math.Clamp(JpegQuality, MinJpegQuality, MaxJpegQuality),
            SaveFolder = string.IsNullOrWhiteSpace(SaveFolder) ? defaults.SaveFolder : SaveFolder.Trim(),
            FileNamePattern = string.IsNullOrWhiteSpace(FileNamePattern) ? defaults.FileNamePattern : FileNamePattern,
            RegionHotkey = ValidHotkey(RegionHotkey, defaults.RegionHotkey),
            FullscreenHotkey = ValidHotkey(FullscreenHotkey, defaults.FullscreenHotkey),
            WindowHotkey = ValidHotkey(WindowHotkey, defaults.WindowHotkey),
            RepeatHotkey = ValidHotkey(RepeatHotkey, defaults.RepeatHotkey),
            LoupeZoom = Math.Clamp(LoupeZoom, MinLoupeZoom, MaxLoupeZoom),
            LoupeSize = Math.Clamp(LoupeSize, MinLoupeSize, MaxLoupeSize),
            AnnotationColor = AnnotationColor & 0xFFFFFF,
            AnnotationWidth = Math.Clamp(AnnotationWidth, AnnotationStyle.MinWidth, AnnotationStyle.MaxWidth),
        };
    }

    private (AppCommand Command, string Text)[] HotkeyTexts() =>
    [
        (AppCommand.CaptureRegion, RegionHotkey),
        (AppCommand.CaptureFullscreen, FullscreenHotkey),
        (AppCommand.CaptureWindow, WindowHotkey),
        (AppCommand.RepeatRegion, RepeatHotkey),
    ];

    private static string Default(AppCommand command) => HotkeyDefaults.Bindings[command].ToString();
}

internal static class ImageFormats
{
    public static string Extension(ImageFormat format) => format switch
    {
        ImageFormat.Jpeg => ".jpg",
        ImageFormat.Bmp => ".bmp",
        _ => ".png",
    };

    public static ImageFormat? FromPath(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => ImageFormat.Png,
        ".jpg" or ".jpeg" => ImageFormat.Jpeg,
        ".bmp" => ImageFormat.Bmp,
        _ => null,
    };
}