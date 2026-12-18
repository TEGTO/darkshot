using System.Text;

namespace Darkshot.App;

internal static class StartupWarnings
{
    public const string SnippingToolHint =
        "PrintScreen opens Snipping Tool. Turn off Settings > Accessibility > Keyboard > \"Use the Print screen key to open screen capture\".";

    // Setup starts the app with no window, so a first run says where it went.
    public static string Welcome(IReadOnlyDictionary<AppCommand, Hotkey> bindings) => bindings.TryGetValue(AppCommand.CaptureRegion, out var hotkey)
        ? $"Darkshot runs in the tray. Press {hotkey} to capture; right-click the icon for Options."
        : "Darkshot runs in the tray. Click the icon to capture; right-click it for Options.";

    public static string? Build(IReadOnlyCollection<Hotkey> failedHotkeys, bool printScreenOpensSnippingTool)
    {
        var text = new StringBuilder();
        if (failedHotkeys.Count > 0)
        {
            text.Append("Hotkeys used by another app: ").AppendJoin(", ", failedHotkeys).Append('.');
        }

        if (printScreenOpensSnippingTool)
        {
            text.AppendLine().Append(SnippingToolHint);
        }

        var message = text.ToString().Trim();
        return message.Length == 0 ? null : message;
    }
}