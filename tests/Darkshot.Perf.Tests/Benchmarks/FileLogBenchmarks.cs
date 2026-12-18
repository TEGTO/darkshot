using BenchmarkDotNet.Attributes;
using Darkshot.Logging;

namespace Darkshot.Perf.Tests.Benchmarks;

[MemoryDiagnoser]
public class FileLogBenchmarks
{
    private string _directory = null!;
    private FileLog _log = null!;

    [GlobalSetup]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "darkshot-bench", Guid.NewGuid().ToString("N"));
        _log = FileLog.Create(_directory, LogLevel.Information, DateTime.Now);
    }

    [GlobalCleanup]
    public void Cleanup() => Directory.Delete(_directory, recursive: true);

    [Benchmark]
    public void Write() => _log.Information("capture saved");

    [Benchmark]
    public void WriteFiltered() => _log.Write(LogLevel.Information - 1, "dropped");
}