using Microsoft.Win32;

namespace Darkshot.App;

internal static class SnippingToolSetting
{
    // An absent value means the user never touched the toggle; its default differs between Windows builds, so don't nag.
    public static bool PrintScreenOpensSnippingTool() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Keyboard", "PrintScreenKeyForSnippingEnabled", null) is 1;
}