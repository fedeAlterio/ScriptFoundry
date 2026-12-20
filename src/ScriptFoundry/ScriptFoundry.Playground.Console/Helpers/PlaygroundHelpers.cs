using ScriptFoundry.Playground.Configuration;

namespace ScriptFoundry.Playground.Helpers;

internal static class PlaygroundHelpers
{
    public static async Task RunExamplesAsync(string[] arguments)
    {
        var compiler = CreateExampleCompiler();
        using var synchronous = compiler.Compile<Func<int, int>>(PlaygroundConfiguration.SynchronousSource, "x");
        using var asynchronous = compiler.Compile<Func<int, PricingService, Task<int>>>(PlaygroundConfiguration.AsynchronousSource, "x", "service");
        await PrintExampleResultsAsync(synchronous, asynchronous);
        compiler.PrintRejectedScript();
        var shouldBenchmark = arguments.Contains(PlaygroundConfiguration.BenchmarkArgument);
        if (shouldBenchmark)
        {
            compiler.RunBenchmarks(synchronous);
        }
    }

    private static SafeCompiler CreateExampleCompiler()
    {
        var types = new TypeRegistry();
        types.Register(typeof(PricingService));
        var methods = new MethodRegistry();
        methods.Register(typeof(PricingService).GetMethod(nameof(PricingService.CalculateAsync))!);

        return new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types,
            Methods = methods
        });
    }

    private static async Task PrintExampleResultsAsync(CompiledScript<Func<int, int>> synchronous, CompiledScript<Func<int, PricingService, Task<int>>> asynchronous)
    {
        var input = PlaygroundConfiguration.ExampleInput;
        System.Console.WriteLine($"Sincrono: {synchronous.Function(input)}");
        System.Console.WriteLine($"Asincrono: {await asynchronous.Function(input, new PricingService())}");
        System.Console.WriteLine($"AST: {asynchronous.Analysis.Ast}");
        System.Console.WriteLine($"Script ID: {asynchronous.ScriptId}");
    }

    private static void PrintRejectedScript(this SafeCompiler compiler)
    {
        try
        {
            using var rejected = compiler.Compile<Func<int>>(PlaygroundConfiguration.UnauthorizedSource);
        }
        catch (ScriptCompilationException exception)
        {
            System.Console.WriteLine($"Rifiutato: {exception.Message}");
        }
    }
}
