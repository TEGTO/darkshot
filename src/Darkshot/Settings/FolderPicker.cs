using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Shell;

namespace Darkshot.Settings;

// The modern Explorer "Select folder" dialog (IFileOpenDialog with FOS_PICKFOLDERS).
internal static unsafe class FolderPicker
{
    private static readonly Guid ClsidFileOpenDialog = new("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7");
    private const int ErrorCancelled = unchecked((int)0x800704C7);

    public static string? Pick(HWND owner, string startFolder)
    {
        IFileOpenDialog* dialog = null;
        IShellItem* start = null;
        IShellItem* result = null;
        try
        {
            var clsid = ClsidFileOpenDialog;
            var iid = IFileOpenDialog.IID_Guid;
            PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_INPROC_SERVER, &iid, (void**)&dialog).ThrowOnFailure();
            dialog->SetOptions(FILEOPENDIALOGOPTIONS.FOS_PICKFOLDERS | FILEOPENDIALOGOPTIONS.FOS_FORCEFILESYSTEM);

            var itemIid = IShellItem.IID_Guid;
            fixed (char* path = startFolder)
            {
                // A folder that no longer exists just means the dialog opens at its default place.
                if (Directory.Exists(startFolder) && PInvoke.SHCreateItemFromParsingName(path, null, &itemIid, (void**)&start).Succeeded)
                {
                    dialog->SetFolder(start);
                }
            }

            dialog->Show(owner);
            dialog->GetResult(&result);
            PWSTR name;
            result->GetDisplayName(SIGDN.SIGDN_FILESYSPATH, &name);
            try
            {
                return name.ToString();
            }
            finally
            {
                PInvoke.CoTaskMemFree(name.Value);
            }
        }
        catch (COMException ex) when (ex.HResult == ErrorCancelled)
        {
            return null;
        }
        finally
        {
            Release(result);
            Release(start);
            Release(dialog);
        }
    }

    private static void Release<T>(T* com)
        where T : unmanaged
    {
        if (com is not null)
        {
            ((IUnknown*)com)->Release();
        }
    }
}