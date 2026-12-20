namespace ScriptFoundry.Playground.Configuration;

internal static class PlaygroundConfiguration
{
    internal const string BenchmarkArgument = "--benchmark";
    internal const string SkipPauseArgument = "--no-pause";
    internal const int BenchmarkIterations = 1_000_000;
    internal const int WarmupIterations = 10_000;
    internal const int CompilationIterations = 10;
    internal const int ExampleInput = 15;
    internal const string SynchronousSource = """
        int result = 0;
        if (x > 10)
        {
            result = x * 2;
        }
        else
        {
            result = x;
        }

        return result;
        """;
    internal const string AsynchronousSource = """
        var total = 0;
        if (x > 10)
        {
            total = await service.CalculateAsync(x);
        }

        return total;
        """;
    internal const string UnauthorizedSource = """
        System.IO.File.Delete("test.txt");
        return 0;
        """;
}
