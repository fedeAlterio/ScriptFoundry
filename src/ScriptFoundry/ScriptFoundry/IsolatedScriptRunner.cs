namespace ScriptFoundry;

/// <summary>A separate, killable worker for scripts accepting and returning JSON scalar values.</summary>
public sealed class IsolatedScriptRunner
{
    private readonly WorkerAssemblyPath _workerAssemblyPath;
    private readonly IsolatedScriptOptions _options;

    public IsolatedScriptRunner(string workerAssemblyPath, string dotnetHostPath = IsolationConfiguration.DefaultDotnetHostPath) : this(workerAssemblyPath, new IsolatedScriptOptions
    {
        DotnetHostPath = dotnetHostPath
    })
    {
    }

    public IsolatedScriptRunner(string workerAssemblyPath, IsolatedScriptOptions options)
    {
        ScriptFoundryException.ThrowIfNull(options);
        ScriptFoundryException.ThrowIfOptionsAreInvalid(options);
        _workerAssemblyPath = new WorkerAssemblyPath(workerAssemblyPath);
        _options = options;
    }

    public Task<TResult> ExecuteAsync<TInput, TResult>(string source, TInput input, bool isAsync = false, CancellationToken cancellationToken = default)
    {
        return ExecuteAsync<TInput, TResult>(source, input, _options.Timeout, isAsync, cancellationToken);
    }

    public async Task<TResult> ExecuteAsync<TInput, TResult>(string source, TInput input, TimeSpan timeout, bool isAsync = false, CancellationToken cancellationToken = default)
    {
        ScriptFoundryException.ThrowIfNull(source);
        ScriptCompilationException.ThrowIfSourceIsTooLong(source, _options.MaxSourceLength);
        ScriptFoundryException.ThrowIfWorkerTimeoutIsInvalid(timeout);

        var payload = new ScriptSource(source).CreateWorkerPayload<TInput, TResult>(input, isAsync);
        using var process = _workerAssemblyPath.CreateWorkerProcess(_options.DotnetHostPath);
        var response = await process.ExecuteWorkerAsync(payload, timeout, cancellationToken);

        return response.ReadWorkerResult<TResult>();
    }
}
