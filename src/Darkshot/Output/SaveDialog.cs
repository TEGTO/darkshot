using Darkshot.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Controls.Dialogs;

namespace Darkshot.Output;

internal static unsafe class SaveDialog
{
    private const int MaxPath = 32768;
    private const string Filter = "PNG image\0*.png\0JPEG image\0*.jpg;*.jpeg\0BMP image\0*.bmp\0\0";

    // GetSaveFileName without hooks shows the same modern Explorer dialog as IFileSaveDialog, with far less COM.
    public static (string Path, ImageFormat Format)? Show(HWND owner, string folder, string fileName, ImageFormat format)
    {
        var buffer = new char[MaxPath];
        fileName.AsSpan(0, Math.Min(fileName.Length, MaxPath - 1)).CopyTo(buffer);

        fixed (char* file = buffer)
        fixed (char* filter = Filter)
        fixed (char* initialDir = folder)
        fixed (char* defaultExt = ImageFormats.Extension(format)[1..])
        {
            var dialog = new OPENFILENAMEW
            {
                lStructSize = (uint)sizeof(OPENFILENAMEW),
                hwndOwner = owner,
                lpstrFilter = filter,
                nFilterIndex = (uint)format + 1,
                lpstrFile = file,
                nMaxFile = MaxPath,
                lpstrInitialDir = initialDir,
                lpstrDefExt = defaultExt,
                Flags = OPEN_FILENAME_FLAGS.OFN_OVERWRITEPROMPT | OPEN_FILENAME_FLAGS.OFN_PATHMUSTEXIST
                    | OPEN_FILENAME_FLAGS.OFN_NOCHANGEDIR | OPEN_FILENAME_FLAGS.OFN_EXPLORER,
            };

            if (!PInvoke.GetSaveFileName(&dialog))
            {
                return null; // cancelled (or failed; CommDlgExtendedError would tell, but both mean "nothing saved")
            }

            var path = new string(file);
            var chosen = ImageFormats.FromPath(path) ?? (ImageFormat)(dialog.nFilterIndex - 1);
            return (path, chosen);
        }
    }
}