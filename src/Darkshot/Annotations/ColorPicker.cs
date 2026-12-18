using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Controls.Dialogs;

namespace Darkshot.Annotations;

// The native colour dialog, its custom slots preloaded with the presets. Colors are 0xRRGGBB.
internal sealed unsafe class ColorPicker
{
    public static readonly uint[] Presets = [0xFF3B30, 0xFF9500, 0xFFCC00, 0x34C759, 0x00C7BE, 0x007AFF, 0x8B5CF6, 0xFFFFFF];

    // Lives as long as the app, so colours the user adds to the custom slots are still there next time.
    private readonly COLORREF[] _custom = Enumerable.Range(0, 16)
        .Select(i => ToColorRef(i < Presets.Length ? Presets[i] : 0x000000)).ToArray();

    public uint? Pick(HWND owner, uint current)
    {
        fixed (COLORREF* custom = _custom)
        {
            var dialog = new CHOOSECOLORW
            {
                lStructSize = (uint)sizeof(CHOOSECOLORW),
                hwndOwner = owner,
                rgbResult = ToColorRef(current),
                lpCustColors = custom,
                Flags = CHOOSECOLOR_FLAGS.CC_RGBINIT | CHOOSECOLOR_FLAGS.CC_FULLOPEN,
            };

            return PInvoke.ChooseColor(&dialog) ? FromColorRef(dialog.rgbResult) : null;
        }
    }

    // COLORREF is 0x00BBGGRR.
    public static COLORREF ToColorRef(uint rgb) => new(((rgb & 0xFF) << 16) | (rgb & 0xFF00) | ((rgb >> 16) & 0xFF));

    public static uint FromColorRef(COLORREF color) => ToColorRef(color.Value).Value;
}