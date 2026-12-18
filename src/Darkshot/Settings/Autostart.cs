using Microsoft.Win32;

namespace Darkshot.Settings;

// "Start with Windows" is a value under HKCU\...\Run, the same place Task Manager's Startup tab reads.
internal sealed class Autostart(string valueName = Autostart.ValueName)
{
    public const string ValueName = "Darkshot";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(valueName) is string { Length: > 0 };
    }

    // Quoted: install paths contain spaces.
    public void Enable(string exePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.SetValue(valueName, $"\"{exePath}\"");
    }

    public void Disable()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue(valueName, throwOnMissingValue: false);
    }

    public void Set(bool enabled, string exePath)
    {
        if (enabled)
        {
            Enable(exePath);
        }
        else
        {
            Disable();
        }
    }
}