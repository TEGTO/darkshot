using Darkshot.Capture;

namespace Darkshot.Tests.Capture;

public sealed class DimmerTests
{
    [Test]
    public void Halve_EveryChannel_IsHalvedWithoutBleeding()
    {
        uint[] source = [0xFFFFFFFF, 0x00000000, 0x01FF8040, 0xFF010101];
        var target = new uint[source.Length];

        Dimmer.Halve(source, target);

        Assert.That(target, Is.EqualTo(new uint[] { 0x7F7F7F7F, 0x00000000, 0x007F4020, 0x7F000000 }));
    }

    // Lengths around the SIMD width exercise both the vector loop and the scalar tail.
    [TestCase(1)]
    [TestCase(7)]
    [TestCase(16)]
    [TestCase(1001)]
    public void Halve_AnyLength_MatchesScalarResult(int length)
    {
        var source = Enumerable.Range(0, length).Select(i => (uint)(i * 2654435761u)).ToArray();
        var target = new uint[length];

        Dimmer.Halve(source, target);

        Assert.That(target, Is.EqualTo(source.Select(p => (p >> 1) & 0x7F7F7F7Fu).ToArray()));
    }

    [Test]
    public void Halve_TargetTooSmall_Throws()
    {
        Assert.That(() => Dimmer.Halve(new uint[4], new uint[3]), Throws.ArgumentException);
    }
}