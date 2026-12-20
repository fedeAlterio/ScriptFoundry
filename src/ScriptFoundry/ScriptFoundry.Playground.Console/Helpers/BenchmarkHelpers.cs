using System.Diagnostics;
using ScriptFoundry.Playground.Configuration;

namespace ScriptFoundry.Playground.Helpers;

internal static class BenchmarkHelpers
{
    public static void RunBenchmarks(this SafeCompiler compiler, CompiledScript<Func<int, int>> script)
    {
        script.Function.WarmUp();
        script.Function.MeasureDelegateInvocations();
        compiler.MeasureCachedCompilations(script.Source);
    }

    private static void WarmUp(this Func<int, int> function)
    {
        for (var index = 0; index < PlaygroundConfiguration.WarmupIterations; index++)
        {
            _ = function(index);
        }
    }

    private static void MeasureDelegateInvocations(this Func<int, int> function)
    {
        var iterations = PlaygroundConfiguration.BenchmarkIterations;
        var stopwatch = Stopwatch.StartNew();
        long checksum = 0;

        for (var index = 0; index < iterations; index++)
        {
            checksum += function(index);
        }

        stopwatch.Stop();
        System.Console.WriteLine($"Benchmark IL: {iterations:N0} invocazioni, {stopwatch.Elapsed.TotalMilliseconds:F2} ms, checksum {checksum}.");
    }

    private static void MeasureCachedCompilations(this SafeCompiler compiler, string source)
    {
        var iterations = PlaygroundConfiguration.CompilationIterations;
        var stopwatch = Stopwatch.StartNew();

        for (var index = 0; index < iterations; index++)
        {
            using var cached = compiler.Compile<Func<int, int>>(source, "x");
        }

        stopwatch.Stop();
        System.Console.WriteLine($"Compilazione con cache (include rivalidazione): {stopwatch.Elapsed.TotalMilliseconds / iterations:F2} ms/script.");
    }
}
