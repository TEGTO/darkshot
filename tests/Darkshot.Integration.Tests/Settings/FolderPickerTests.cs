using Darkshot.Settings;
using Windows.Win32.Foundation;

namespace Darkshot.Integration.Tests.Settings;

// Opens the real Explorer folder dialog for a moment.
[NonParallelizable]
public sealed class FolderPickerTests
{
    private string _folder = null!;

    [SetUp]
    public void SetUp() => _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"darkshot-pick-{Guid.NewGuid():N}")).FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_folder);

    [Test]
    public void Pick_Ok_ReturnsStartFolder()
    {
        var picked = DialogDriver.ShowAndPress(() => FolderPicker.Pick(HWND.Null, _folder), DialogDriver.IdOk);

        Assert.That(picked, Is.EqualTo(_folder).IgnoreCase);
    }

    [Test]
    public void Pick_Cancel_ReturnsNull()
    {
        Assert.That(DialogDriver.ShowAndPress(() => FolderPicker.Pick(HWND.Null, _folder), DialogDriver.IdCancel), Is.Null);
    }
}