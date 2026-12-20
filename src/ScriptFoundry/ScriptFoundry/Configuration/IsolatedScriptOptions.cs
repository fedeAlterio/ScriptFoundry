namespace ScriptFoundry;

public sealed record IsolatedScriptOptions
{
    public string DotnetHostPath { get; init; } = IsolationConfiguration.DefaultDotnetHostPath;

    public int MaxSourceLength { get; init; } = new SafeCompilerOptions().MaxSourceLength;

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(5);
}
