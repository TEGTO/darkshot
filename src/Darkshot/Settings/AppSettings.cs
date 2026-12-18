namespace Darkshot.Settings;

internal enum ImageFormat
{
    Png,
    Jpeg,
    Bmp,
}

// Defaults from the PRD (§4.8). Loading/saving and the Options dialog arrive in M7.
internal sealed record AppSettings
{
    public ImageFormat Format { get; init; } = ImageFormat.Png;

    public int JpegQuality { get; init; } = 90;

    public string SaveFolder { get; init; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Darkshot");

    public string FileNamePattern { get; init; } = "Darkshot_{yyyy}-{MM}-{dd}_{HH}-{mm}-{ss}";

    public bool AutoSaveOnCopy { get; init; }

    public bool IncludeCursor { get; init; }

    public bool FullscreenAllMonitors { get; init; }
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