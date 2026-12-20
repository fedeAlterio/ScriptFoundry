namespace ScriptFoundry.Tests;

public sealed class StepBudgetService
{
    public int Value { get; set; }

    public int Unrestricted(Func<int> body)
    {
        return body();
    }

    public Func<int> Keep(Func<int> body)
    {
        return body;
    }

    private readonly TaskCompletionSource _backgroundWorkMayStart = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Task<int[]>? Later { get; private set; }

    internal Func<int>? Stored { get; private set; }

    public int Background(Func<int> body)
    {
        Later = Task.Run(async () =>
        {
            await _backgroundWorkMayStart.Task;
            return Enumerable.Range(0, 50).Select(_ => body()).ToArray();
        });
        return 0;
    }

    internal void LetTheBackgroundWorkStart()
    {
        _backgroundWorkMayStart.SetResult();
    }

    public int Store(Func<int> body)
    {
        Stored = body;
        return 0;
    }

    public int Fire()
    {
        return Stored!();
    }

    public async ValueTask<int> UnrestrictedAsync(Func<ValueTask<int>> body)
    {
        return await body();
    }
}

public sealed class StepBudgetTests
{
    [Theory]
    [InlineData("var total = 0; for (var j = 0; j < 500; j++) { total += service.Unrestricted(() => { var t = 0; for (var i = 0; i < 500; i++) { t++; } return t; }); } return total;")]
    [InlineData("return service.Unrestricted(() => { var a = 0; for (var i = 0; i < 300; i++) { a += service.Unrestricted(() => { var b = 0; for (var k = 0; k < 300; k++) { b++; } return b; }); } return a; });")]
    [InlineData("int F(int n) { if (n == 0) { return 0; } return service.Unrestricted(() => { var s = 0; for (var i = 0; i < 900; i++) { s++; } return s + F(n - 1); }); } return F(20);")]
    public void CallbacksInvokedDuringARunShareTheStepBudgetOfThatRun(string source)
    {
        using var script = CompilerWithSteps(1000).Compile<Func<StepBudgetService, int>>(source, "service");

        Assert.Throws<ScriptExecutionLimitExceededException>(() => script.Function(new StepBudgetService()));
    }

    [Fact]
    public async Task AnAsyncScriptWithoutAResultSharesItsBudgetWithTheCallbacksItRuns()
    {
        using var script = CompilerWithSteps(1000).Compile<Func<StepBudgetService, Task>>("for (var j = 0; j < 500; j++) { if (j < 0) { return; } service.Value += service.Unrestricted(() => { var t = 0; for (var i = 0; i < 500; i++) { t++; } return t; }); } await service.UnrestrictedAsync(async () => 1);", "service");

        await Assert.ThrowsAsync<ScriptExecutionLimitExceededException>(() => script.Function(new StepBudgetService()));
    }

    [Fact]
    public async Task AnAsyncScriptSharesItsBudgetWithTheCallbacksItAwaits()
    {
        using var script = CompilerWithSteps(1000).Compile<Func<StepBudgetService, Task<int>>>("var total = 0; for (var j = 0; j < 500; j++) { total += await service.UnrestrictedAsync(async () => { var t = 0; for (var i = 0; i < 500; i++) { t++; } return t; }); } return total;", "service");

        await Assert.ThrowsAsync<ScriptExecutionLimitExceededException>(() => script.Function(new StepBudgetService()));
    }

    [Fact]
    public async Task AnAsyncScriptThatStaysWithinItsBudgetStillRunsItsCallbacks()
    {
        using var script = CompilerWithSteps(1000).Compile<Func<StepBudgetService, Task>>("for (var j = 0; j < 3; j++) { service.Value += service.Unrestricted(() => { var t = 0; for (var i = 0; i < 10; i++) { t++; } return t; }); } await service.UnrestrictedAsync(async () => 1); return;", "service");
        var service = new StepBudgetService();

        await script.Function(service);

        Assert.Equal(30, service.Value);
    }

    [Fact]
    public void ACallbackTheHostRunsLaterGetsAFreshBudgetEveryTime()
    {
        using var script = CompilerWithSteps(1000).Compile<Func<StepBudgetService, Func<int>>>("for (var j = 0; j < 900; j++) { } return service.Keep(() => { var total = 0; for (var i = 0; i < 900; i++) { total++; } return total; });", "service");
        var body = script.Function(new StepBudgetService());

        var totals = Enumerable.Range(0, 50).Select(_ => body()).ToArray();

        Assert.All(totals, total => Assert.Equal(900, total));
    }

    [Fact]
    public async Task WorkTheHostStartsDuringARunGetsAFreshBudgetOnceTheRunHasEnded()
    {
        using var script = CompilerWithSteps(1000).Compile<Func<StepBudgetService, int>>("var a = 0; for (var j = 0; j < 3; j++) { a++; } return service.Background(() => { var t = 0; for (var i = 0; i < 900; i++) { t++; } return t; });", "service");
        var service = new StepBudgetService();

        script.Function(service);
        service.LetTheBackgroundWorkStart();
        var totals = await service.Later!;

        Assert.All(totals, total => Assert.Equal(900, total));
    }

    [Fact]
    public void ACallbackStoredByAnotherScriptCountsAgainstTheRunThatFiresIt()
    {
        var compiler = CompilerWithSteps(1000);
        using var storing = compiler.Compile<Func<StepBudgetService, int>>("return service.Store(() => { var t = 0; for (var i = 0; i < 900; i++) { t++; } return t; });", "service");
        using var firing = compiler.Compile<Func<StepBudgetService, int>>("var s = 0; for (var j = 0; j < 500; j++) { s += service.Fire(); } return s;", "service");
        var service = new StepBudgetService();
        storing.Function(service);

        Assert.Throws<ScriptExecutionLimitExceededException>(() => firing.Function(service));
    }

    [Fact]
    public void CompilingTheAstOfAScriptWhoseOnlyLoopIsInACallbackReportsNoWarnings()
    {
        var compiler = CompilerWithSteps(1000);
        var analysis = compiler.Analyze<Func<StepBudgetService, int>>("return service.Unrestricted(() => { var t = 0; while (t < 3) { t++; } return t; });", "service");

        using var script = compiler.Compile<Func<StepBudgetService, int>>(analysis.Ast, "service");

        Assert.Empty(script.Diagnostics.Items);
        Assert.Equal(3, script.Function(new StepBudgetService()));
    }

    [Fact]
    public void TheStepBudgetWrapperDoesNotUseUpTheNestingAllowedToTheScript()
    {
        var compiler = CompilerWithSteps(100_000);
        var nestedIfs = string.Concat(Enumerable.Repeat("if (service != null) { ", 20)) + "service.Value++;" + string.Concat(Enumerable.Repeat(" }", 20));
        var callbackWithNestedIfs = "service.Unrestricted(() => { for (var i = 0; i < 1; i++) { } " + string.Concat(Enumerable.Repeat("if (service != null) { ", 16)) + "service.Value++;" + string.Concat(Enumerable.Repeat(" }", 16)) + " return 0; });";
        var nestedLoopingCallbacks = string.Concat(Enumerable.Repeat("service.Unrestricted(() => { for (var i = 0; i < 1; i++) { } return ", 5)) + "1" + string.Concat(Enumerable.Repeat("; })", 5)) + ";";

        using var topLevel = compiler.Compile<Func<StepBudgetService, int>>("for (var i = 0; i < 1; i++) { } " + nestedIfs + " return service.Value;", "service");
        using var callback = compiler.Compile<Func<StepBudgetService, int>>(callbackWithNestedIfs + " return service.Value;", "service");
        using var nested = compiler.Compile<Func<StepBudgetService, int>>("return " + nestedLoopingCallbacks, "service");

        Assert.Equal(1, topLevel.Function(new StepBudgetService()));
        Assert.Equal(1, callback.Function(new StepBudgetService()));
        Assert.Equal(1, nested.Function(new StepBudgetService()));
    }

    private static SafeCompiler CompilerWithSteps(long steps)
    {
        var types = new TypeRegistry();
        types.Register(typeof(StepBudgetService), TypeAccess.PublicMembers);
        types.Register(typeof(Func<int>));
        types.Register(typeof(Func<ValueTask<int>>));

        return new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types,
            Options = new SafeCompilerOptions
            {
                MaxLoopIterationsAndLocalFunctionCalls = steps
            }
        });
    }
}
