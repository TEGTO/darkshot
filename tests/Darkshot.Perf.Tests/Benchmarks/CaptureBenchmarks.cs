using BenchmarkDotNet.Attributes;
using Darkshot.Capture;
using System.Drawing;

namespace Darkshot.Perf.Tests.Benchmarks;

// G3 budget is 100 ms on 2× 4K; these isolate the per-pixel costs that grow with screen size.
[MemoryDiagnoser]
public class CaptureBenchmarks
{
    private uint[] _source = null!;
    private uint[] _target = null!;

    [Params(1920 * 1080, 3840 * 2160 * 2)]
    public int Pixels { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _source = [.. Enumerable.Range(0, Pixels).Select(i => (uint)i * 2654435761u)];
        _target = new uint[Pixels];
    }

    [Benchmark]
    public void Dim() => Dimmer.Halve(_source, _target);

    // Real BitBlt of this machine's virtual screen plus dimming: the whole pre-overlay cost.
    [Benchmark]
    public static void CaptureVirtualScreen()
    {
        using var capture = CapturedScreen.Capture(CapturedScreen.VirtualScreen());
    }

    [Benchmark]
    public void AllocateFrameBuffers()
    {
        var side = (int)Math.Sqrt(Pixels);
        using var frame = CapturedScreen.Blank(new Rectangle(0, 0, side, side));
    }
}