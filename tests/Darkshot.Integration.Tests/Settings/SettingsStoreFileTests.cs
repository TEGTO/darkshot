using Darkshot.Settings;

namespace Darkshot.Integration.Tests.Settings;

public sealed class SettingsStoreFileTests
{
    private string _folder = null!;
    private string _path = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), $"darkshot-tests-{Guid.NewGuid():N}");
        _path = Path.Combine(_folder, "nested", "settings.json");
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Test]
    public void Load_MissingFile_ReturnsDefaultsWithoutWarning()
    {
        var (settings, exists, warning) = SettingsStore.Load(_path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings, Is.EqualTo(new AppSettings()));
            Assert.That(exists, Is.False);
            Assert.That(warning, Is.Null);
        }
    }

    [Test]
    public void Save_ThenLoad_CreatesFolderAndRoundTrips()
    {
        var settings = new AppSettings { Format = ImageFormat.Jpeg, IncludeCursor = true };

        SettingsStore.Save(_path, settings);
        var (loaded, exists, warning) = SettingsStore.Load(_path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded, Is.EqualTo(settings));
            Assert.That(exists, Is.True);
            Assert.That(warning, Is.Null);
            Assert.That(File.Exists(_path + ".tmp"), Is.False, "temporary file swapped in");
        }
    }

    [TestCase("{ not json")]
    [TestCase("null")]
    public void Load_CorruptFile_ReturnsDefaultsWithWarning(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, content);

        var (settings, exists, warning) = SettingsStore.Load(_path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings, Is.EqualTo(new AppSettings()));
            Assert.That(exists, Is.True);
            Assert.That(warning, Does.Contain("using defaults"));
        }
    }

    [Test]
    public void Save_OverCorruptFile_ReplacesIt()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, "{ not json");

        SettingsStore.Save(_path, new AppSettings { JpegQuality = 42 });

        Assert.That(SettingsStore.Load(_path).Settings.JpegQuality, Is.EqualTo(42));
    }
}