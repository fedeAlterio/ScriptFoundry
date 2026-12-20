namespace ScriptFoundry;

public sealed record SafeCompilerOptions
{
    public int MaxSourceLength { get; init; } = 32_768;

    public int MaxAstNodes { get; init; } = 4_096;

    public int MaxAstDepth { get; init; } = 64;

    public int CacheCapacity { get; init; } = 64;

    public int MaxBatchScripts { get; init; } = 10_000;

    public int MaxBatchSourceLength { get; init; } = 8_388_608;

    public long MaxLoopIterationsAndLocalFunctionCalls { get; init; } = 100_000;

    public int MaxLocalFunctionCallDepth { get; init; } = 64;
}
