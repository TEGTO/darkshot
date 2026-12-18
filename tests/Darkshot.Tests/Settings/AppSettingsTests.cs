using Darkshot.App;
using Darkshot.Settings;

namespace Darkshot.Tests.Settings;

public sealed class AppSettingsTests
{
    [Test]
    public void Hotkeys_Defaults_MatchPrd()
    {
        Assert.That(new AppSettings().Hotkeys(), Is.EquivalentTo(HotkeyDefaults.Bindings));
    }

    [Test]
    public void Hotkeys_EmptyText_LeavesActionUnbound()
    {
        var settings = new AppSettings { WindowHotkey = string.Empty };

        Assert.That(settings.Hotkeys().ContainsKey(AppCommand.CaptureWindow), Is.False);
    }

    [Test]
    public void WithHotkeys_Bindings_StoresTextAndBlanksMissing()
    {
        var settings = new AppSettings().WithHotkeys(new Dictionary<AppCommand, Hotkey>
        {
            [AppCommand.CaptureRegion] = new(HotkeyModifiers.Control | HotkeyModifiers.Shift, 'A'),
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.RegionHotkey, Is.EqualTo("Ctrl+Shift+A"));
            Assert.That(settings.FullscreenHotkey, Is.Empty);
            Assert.That(settings.WindowHotkey, Is.Empty);
            Assert.That(settings.RepeatHotkey, Is.Empty);
        }
    }

    [Test]
    public void Normalized_OutOfRangeValues_FallBackOrClamp()
    {
        var settings = new AppSettings
        {
            Format = (ImageFormat)42,
            JpegQuality = 500,
            SaveFolder = "  ",
            FileNamePattern = string.Empty,
            RegionHotkey = "Ctrl+Nope",
            FullscreenHotkey = null!,
            AnnotationColor = 0xFF123456,
            AnnotationWidth = 0,
            LoupeZoom = 1,
            LoupeSize = 5000,
        }.Normalized();
        var defaults = new AppSettings();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.Format, Is.EqualTo(ImageFormat.Png));
            Assert.That(settings.JpegQuality, Is.EqualTo(AppSettings.MaxJpegQuality));
            Assert.That(settings.SaveFolder, Is.EqualTo(defaults.SaveFolder));
            Assert.That(settings.FileNamePattern, Is.EqualTo(AppSettings.DefaultFileNamePattern));
            Assert.That(settings.RegionHotkey, Is.EqualTo(defaults.RegionHotkey));
            Assert.That(settings.FullscreenHotkey, Is.EqualTo(defaults.FullscreenHotkey));
            Assert.That(settings.AnnotationColor, Is.EqualTo(0x123456u));
            Assert.That(settings.AnnotationWidth, Is.EqualTo(1));
            Assert.That(settings.LoupeZoom, Is.EqualTo(AppSettings.MinLoupeZoom));
            Assert.That(settings.LoupeSize, Is.EqualTo(AppSettings.MaxLoupeSize));
        }
    }

    [Test]
    public void Normalized_EmptyHotkey_StaysUnbound()
    {
        Assert.That(new AppSettings { RepeatHotkey = string.Empty }.Normalized().RepeatHotkey, Is.Empty);
    }

    [TestCase("shot.png", "Png")]
    [TestCase("shot.JPEG", "Jpeg")]
    [TestCase("shot.jpg", "Jpeg")]
    [TestCase("shot.bmp", "Bmp")]
    [TestCase("shot.gif", null)]
    public void FromPath_Extension_MapsToFormat(string path, string? expected)
    {
        Assert.That(ImageFormats.FromPath(path)?.ToString(), Is.EqualTo(expected));
    }
}