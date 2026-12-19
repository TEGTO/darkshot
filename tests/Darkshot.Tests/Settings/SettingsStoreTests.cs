using Darkshot.Settings;

namespace Darkshot.Tests.Settings;

public sealed class SettingsStoreTests
{
    [Test]
    public void Deserialize_SerializedSettings_RoundTrips()
    {
        var settings = new AppSettings
        {
            Format = ImageFormat.Jpeg,
            JpegQuality = 75,
            SaveFolder = @"D:\Shots",
            AutoSaveOnCopy = true,
            RepeatHotkey = string.Empty,
            AnnotationColor = 0x00C7BE,
            LoupeZoom = 12,
            LoupeSize = 180,
            ShowLoupe = false,
            SnippingHintShown = true,
        };

        Assert.That(SettingsStore.Deserialize(SettingsStore.Serialize(settings)), Is.EqualTo(settings));
    }

    [Test]
    public void Deserialize_OldDefaultFileName_MovesToTheNewDefault()
    {
        var settings = SettingsStore.Deserialize("""{ "FileNamePattern": "Darkshot_{yyyy}-{MM}-{dd}_{HH}-{mm}-{ss}" }""");

        Assert.That(settings!.FileNamePattern, Is.EqualTo("Screenshot_{yyyy}-{MM}-{dd}_{HH}-{mm}-{ss}"));
    }

    [Test]
    public void Deserialize_ChangedFileName_IsKept()
    {
        var settings = SettingsStore.Deserialize("""{ "FileNamePattern": "Darkshot_{n}" }""");

        Assert.That(settings!.FileNamePattern, Is.EqualTo("Darkshot_{n}"));
    }

    [Test]
    public void Serialize_Format_IsWrittenAsName()
    {
        Assert.That(SettingsStore.Serialize(new AppSettings { Format = ImageFormat.Bmp }), Does.Contain("\"Format\": \"Bmp\""));
    }

    [Test]
    public void Deserialize_PartialFileWithComments_KeepsDefaultsForTheRest()
    {
        var settings = SettingsStore.Deserialize("""
            {
              // hand-edited
              "JpegQuality": 60,
              "SomethingFromANewerVersion": true,
            }
            """);

        Assert.That(settings, Is.EqualTo(new AppSettings { JpegQuality = 60 }));
    }

    [Test]
    public void Deserialize_WrongTypes_KeepDefaults()
    {
        var settings = SettingsStore.Deserialize("""{ "JpegQuality": "high", "IncludeCursor": 1, "SaveFolder": 7, "AnnotationColor": -1, "Format": "Gif" }""");

        Assert.That(settings, Is.EqualTo(new AppSettings()));
    }

    [TestCase("null")]
    [TestCase("[1, 2]")]
    public void Deserialize_NotAnObject_ReturnsNull(string json)
    {
        Assert.That(SettingsStore.Deserialize(json), Is.Null);
    }

    [Test]
    public void Serialize_NonAsciiFolder_StaysReadable()
    {
        Assert.That(SettingsStore.Serialize(new AppSettings { SaveFolder = @"D:\Знімки" }), Does.Contain("Знімки"));
    }

    [Test]
    public void Deserialize_OutOfRange_IsNormalized()
    {
        Assert.That(SettingsStore.Deserialize("""{ "JpegQuality": -5 }""")!.JpegQuality, Is.EqualTo(AppSettings.MinJpegQuality));
    }
}