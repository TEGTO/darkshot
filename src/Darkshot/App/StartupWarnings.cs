using System.Text;

namespace Darkshot.App;

internal static class StartupWarnings
{
    public const string SnippingToolHint =
        "PrintScreen opens Snipping Tool. Turn off Settings > Accessibility > Keyboard > \"Use the Print screen key to open screen capture\".";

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