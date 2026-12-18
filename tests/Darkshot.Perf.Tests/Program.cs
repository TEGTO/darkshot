using BenchmarkDotNet.Running;

namespace Darkshot.Perf.Tests;

public static class Program
{
    // dotnet run -c Release --project tests/Darkshot.Perf.Tests -- --filter *
    public static void Main(string[] args) => BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
}