using Darkshot.Settings;

namespace Darkshot.TestSupport;

// Tests that launch the real exe run it as a fresh install, and a first run writes the settings file. Left behind, that
// file would make a later real first install skip turning on autostart, so the user's own file (or its absence) comes back.
internal sealed class UserSettingsGuard : IDisposable
{
    private readonly string _folder = Path.GetDirectoryName(SettingsStore.DefaultPath)!;
    private readonly bool _folderExisted;
    private readonly byte[]? _saved;

    public UserSettingsGuard()
    {
        _folderExisted = Directory.Exists(_folder);
        _saved = File.Exists(SettingsFile) ? File.ReadAllBytes(SettingsFile) : null;
        if (_saved is not null)
        {
            File.Delete(SettingsFile);
        }
    }

    public static string SettingsFile => SettingsStore.DefaultPath;

    public void Dispose()
    {
        if (_saved is not null)
        {
            File.WriteAllBytes(SettingsFile, _saved);
        }
        else if (!_folderExisted && Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
        else if (File.Exists(SettingsFile))
        {
            File.Delete(SettingsFile);
        }
    }
}