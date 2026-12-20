namespace ScriptFoundry.Tests;

public sealed class AsyncLocalFunctionTests
{
    [Fact]
    public async Task AnAsyncLocalFunctionAwaitsHostCallsAndReturnsAValue()
    {
        using var script = CreateCompiler().Compile<Func<AsyncLambdaService, Task<int>>>("""
            async System.Threading.Tasks.Task<int> NextAsync(int step)
            {
                await service.PauseAsync();
                return service.Increment() * step;
            }

            var total = 0;
            for (var i = 1; i <= 3; i++)
            {
                total += await NextAsync(i);
            }

            return total;
            """, "service");

        Assert.Equal(14, await script.Function(new AsyncLambdaService()));
    }

    [Fact]
    public async Task AnExpressionBodiedAsyncLocalFunctionWorksForAValuelessTask()
    {
        using var script = CreateCompiler().Compile<Func<AsyncLambdaService, Task>>("""
            async System.Threading.Tasks.ValueTask IncrementThroughTheHostAsync() => await service.RunAsync(async () => service.Increment());
            await IncrementThroughTheHostAsync();
            await IncrementThroughTheHostAsync();
            """, "service");
        var service = new AsyncLambdaService();

        await script.Function(service);

        Assert.Equal(2, service.Value);
    }

    [Fact]
    public async Task RecursiveAsyncLocalFunctionsStayWithinTheCallDepthLimit()
    {
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = CreateTypes(),
            Options = new SafeCompilerOptions
            {
                MaxLocalFunctionCallDepth = 16
            }
        });
        using var script = compiler.Compile<Func<AsyncLambdaService, Task<int>>>("""
            async System.Threading.Tasks.Task<int> CountDownAsync(int n)
            {
                await service.PauseAsync();
                return n == 0 ? 0 : 1 + await CountDownAsync(n - 1);
            }

            return await CountDownAsync(100);
            """, "service");

        await Assert.ThrowsAsync<ScriptExecutionLimitExceededException>(() => script.Function(new AsyncLambdaService()));
    }

    [Fact]
    public void AnAsyncLocalFunctionReturningVoidIsRejected()
    {
        Assert.Throws<ScriptCompilationException>(() => CreateCompiler().Compile<Func<AsyncLambdaService, Task>>("async void Run() { await service.PauseAsync(); } Run();", "service"));
    }

    [Fact]
    public void TheAstMarksTheLocalFunctionAsAsync()
    {
        var analysis = CreateCompiler().Analyze<Func<AsyncLambdaService, Task>>("async System.Threading.Tasks.Task RunAsync() { await service.PauseAsync(); } await RunAsync();", "service");
        var function = Assert.Single(ScriptAst.NodesInSourceOrder(analysis.Ast).OfType<LocalFunctionDeclarationNode>());

        Assert.True(function.IsAsync);
    }

    private static SafeCompiler CreateCompiler()
    {
        return new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = CreateTypes()
        });
    }

    private static TypeRegistry CreateTypes()
    {
        var types = new TypeRegistry();
        types.Register(typeof(AsyncLambdaService), TypeAccess.PublicMembers);
        types.Register(typeof(Func<ValueTask>));
        types.Register(typeof(ValueTask));
        types.Register(typeof(Task<int>));

        return types;
    }
}
