using Darkshot.Output;
using Darkshot.Settings;

namespace Darkshot.Tests.Output;

public sealed class FileNamePatternTests
{
    private const string Folder = @"C:\shots";
    private static readonly DateTime Now = new(2026, 3, 7, 9, 5, 2, DateTimeKind.Local);

    [Test]
    public void Expand_AllDateTokens_AreZeroPadded()
    {
        Assert.That(FileNamePattern.Expand(AppSettings.DefaultFileNamePattern, Now), Is.EqualTo("Screenshot_2026-03-07_09-05-02"));
    }

    [Test]
    public void UniquePath_NoCollision_UsesExpandedName()
    {
        var path = FileNamePattern.UniquePath(Folder, "shot_{HH}{mm}", Now, ".png", _ => false);

        Assert.That(path, Is.EqualTo(@"C:\shots\shot_0905.png"));
    }

    [Test]
    public void UniquePath_Collisions_AppendSuffix()
    {
        var taken = new HashSet<string> { @"C:\shots\shot.png", @"C:\shots\shot_1.png" };

        var path = FileNamePattern.UniquePath(Folder, "shot", Now, ".png", taken.Contains);

        Assert.That(path, Is.EqualTo(@"C:\shots\shot_2.png"));
    }

    [Test]
    public void UniquePath_CounterToken_TakesLowestFreeNumber()
    {
        var taken = new HashSet<string> { @"C:\shots\shot-1.jpg", @"C:\shots\shot-2.jpg" };

        var path = FileNamePattern.UniquePath(Folder, "shot-{n}", Now, ".jpg", taken.Contains);

        Assert.That(path, Is.EqualTo(@"C:\shots\shot-3.jpg"));
    }

    [Test]
    public void UniquePath_InvalidCharacters_AreRemoved()
    {
        var path = FileNamePattern.UniquePath(Folder, "a:b*c?<d>|e/f\\g.", Now, ".png", _ => false);

        Assert.That(path, Is.EqualTo(@"C:\shots\abcdefg.png"));
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("???")]
    public void UniquePath_NothingLeft_FallsBackToScreenshot(string pattern)
    {
        Assert.That(FileNamePattern.UniquePath(Folder, pattern, Now, ".png", _ => false), Is.EqualTo(@"C:\shots\Screenshot.png"));
    }
}