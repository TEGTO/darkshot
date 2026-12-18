using Darkshot.Output;
using Darkshot.Settings;
using Windows.Win32.Foundation;

namespace Darkshot.Integration.Tests.Output;

// Drives the real Explorer Save dialog: it flashes on screen for a moment.
[NonParallelizable]
public sealed class SaveDialogTests
{
    private string _folder = null!;

    [SetUp]
    public void SetUp() => _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "darkshot-tests", Guid.NewGuid().ToString("N"))).FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, recursive: true);

    [Test]
    public void Show_OkWithSuggestedName_ReturnsPathAndFormat()
    {
        var result = DialogDriver.ShowAndPress(() => SaveDialog.Show(HWND.Null, _folder, "shot.jpg", ImageFormat.Jpeg), DialogDriver.IdOk);

        Assert.That(result, Is.EqualTo((Path.Combine(_folder, "shot.jpg"), ImageFormat.Jpeg)));
    }

    [Test]
    public void Show_Cancel_ReturnsNull()
    {
        var result = DialogDriver.ShowAndPress(() => SaveDialog.Show(HWND.Null, _folder, "shot.png", ImageFormat.Png), DialogDriver.IdCancel);

        Assert.That(result, Is.Null);
    }
}