using Darkshot.Settings;
using Windows.Win32.Foundation;

namespace Darkshot.Output;

// What happens to a finished image: clipboard, Save-as, auto-save.
internal sealed class ImageOutput(HWND owner, Func<AppSettings> settings)
{
    private string? _lastSaveFolder;

    public string? Copy(RasterImage image)
    {
        var current = settings();
        ClipboardWriter.SetImage(owner, image, WicEncoder.Encode(image, ImageFormat.Png, current.JpegQuality));
        return current.AutoSaveOnCopy ? SaveTo(image, current.SaveFolder, current) : null;
    }

    // Returns null when the user cancels the dialog.
    public string? SaveAs(RasterImage image, HWND dialogOwner = default)
    {
        var current = settings();
        var folder = _lastSaveFolder ?? current.SaveFolder;
        Directory.CreateDirectory(folder);
        var suggested = Path.GetFileName(FileNamePattern.UniquePath(folder, current.FileNamePattern, DateTime.Now,
            ImageFormats.Extension(current.Format), File.Exists));

        if (SaveDialog.Show(dialogOwner == default ? owner : dialogOwner, folder, suggested, current.Format) is not { } choice)
        {
            return null;
        }

        File.WriteAllBytes(choice.Path, WicEncoder.Encode(image, choice.Format, current.JpegQuality));
        _lastSaveFolder = Path.GetDirectoryName(choice.Path);
        return choice.Path;
    }

    private static string SaveTo(RasterImage image, string folder, AppSettings current)
    {
        Directory.CreateDirectory(folder);
        var path = FileNamePattern.UniquePath(folder, current.FileNamePattern, DateTime.Now, ImageFormats.Extension(current.Format), File.Exists);
        File.WriteAllBytes(path, WicEncoder.Encode(image, current.Format, current.JpegQuality));
        return path;
    }
}