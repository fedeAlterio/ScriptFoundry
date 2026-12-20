namespace ScriptFoundry.Worker.Configuration;

internal static class WorkerConfiguration
{
    internal static SafeCompilerConfiguration CompilerConfiguration { get; } = new()
    {
        Options = new SafeCompilerOptions
        {
            CacheCapacity = 0
        }
    };
}
