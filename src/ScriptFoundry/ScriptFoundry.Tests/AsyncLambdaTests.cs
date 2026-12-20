namespace ScriptFoundry.Tests;

public sealed class AsyncLambdaService
{
    public int Value { get; set; }

    public int Increment()
    {
        return ++Value;
    }

    public async ValueTask PauseAsync()
    {
        await Task.Yield();
    }

    public async ValueTask RunAsync(Func<ValueTask> body)
    {
        await body();
    }

    public async ValueTask<int> ComputeAsync(Func<ValueTask<int>> body)
    {
        return await body() * 2;
    }

    public int Compute(Func<int> body)
    {
        return body();
    }
}

public sealed class AsyncLambdaTests
{
    [Fact]
    public async Task AnAsyncLambdaAwaitsHostCallsAndWritesThroughTheHost()
    {
        using var script = CreateCompiler().Compile<Func<AsyncLambdaService, Task>>("await service.RunAsync(async () => { await service.PauseAsync(); service.Value = 5; });", "service");
        var service = new AsyncLambdaService();

        await script.Function(service);

        Assert.Equal(5, service.Value);
    }

    [Fact]
    public async Task AnAsyncLambdaReturnsAValueThroughValueTaskOfT()
    {
        using var script = CreateCompiler().Compile<Func<AsyncLambdaService, Task<int>>>("return await service.ComputeAsync(async () => { await service.PauseAsync(); return 21; });", "service");

        Assert.Equal(42, await script.Function(new AsyncLambdaService()));
    }

    [Fact]
    public async Task AnExpressionBodiedAsyncLambdaWorksForAValuelessValueTask()
    {
        using var awaiting = CreateCompiler().Compile<Func<AsyncLambdaService, Task>>("await service.RunAsync(async () => await service.PauseAsync()); service.Value = 3;", "service");
        using var plain = CreateCompiler().Compile<Func<AsyncLambdaService, Task>>("service.Value = 3; await service.RunAsync(async () => service.Increment());", "service");
        var first = new AsyncLambdaService();
        var second = new AsyncLambdaService();

        await awaiting.Function(first);
        await plain.Function(second);

        Assert.Equal((3, 4), (first.Value, second.Value));
    }

    [Fact]
    public void AnAsyncLambdaWhereASynchronousDelegateIsExpectedIsRejected()
    {
        Assert.Throws<ScriptCompilationException>(() => CreateCompiler().Compile<Func<AsyncLambdaService, int>>("return service.Compute(async () => 1);", "service"));
    }

    [Fact]
    public void TheAstMarksTheLambdaAsAsync()
    {
        var analysis = CreateCompiler().Analyze<Func<AsyncLambdaService, Task>>("await service.RunAsync(async () => { await service.PauseAsync(); });", "service");
        var lambda = Assert.Single(ScriptAst.NodesInSourceOrder(analysis.Ast).OfType<LambdaNode>());

        Assert.True(lambda.IsAsync);
    }

    private static SafeCompiler CreateCompiler()
    {
        var types = new TypeRegistry();
        types.Register(typeof(AsyncLambdaService), TypeAccess.PublicMembers);
        types.Register(typeof(Func<ValueTask>));
        types.Register(typeof(Func<ValueTask<int>>));
        types.Register(typeof(Func<int>));

        return new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });
    }
}
