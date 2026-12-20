namespace ScriptFoundry.Tests;

public sealed class CallbackRestrictionService
{
    public int Value { get; set; }

    public int Isolated([ScriptCallbackRestriction(CapturesOnlyScriptParametersAndContext = true)] Func<int> body)
    {
        return body();
    }

    public int Pure([ScriptCallbackRestriction(ForbidsAwaitAndWrites = true)] Func<int> body)
    {
        return body();
    }

    public async ValueTask<int> PureAsync([ScriptCallbackRestriction(ForbidsAwaitAndWrites = true)] Func<ValueTask<int>> body)
    {
        return await body();
    }

    public int Unrestricted(Func<int> body)
    {
        return body();
    }

    public async ValueTask<int> ReadAsync()
    {
        await Task.Yield();
        return Value;
    }
}

public sealed class CallbackRestrictionTests
{
    [Theory]
    [InlineData("return service.Isolated(() => offset + 1);", 4)]
    [InlineData("return service.Isolated(() => { var inner = 2; return inner + offset; });", 5)]
    [InlineData("return service.Isolated(() => service.Value + offset);", 10)]
    public void AnIsolatedCallbackUsesItsOwnLocalsTheScriptParametersAndTheContext(string source, int expected)
    {
        using var script = CreateCompiler().Compile<Func<CallbackRestrictionService, int, int>>(source, "service", "offset");

        Assert.Equal(expected, script.Function(new CallbackRestrictionService { Value = 7 }, 3));
    }

    [Theory]
    [InlineData("var local = 1; return service.Isolated(() => local);")]
    [InlineData("var local = 1; return service.Isolated(() => { local = 2; return 0; });")]
    [InlineData("int Twice(int value) => value * 2; return service.Isolated(() => Twice(offset));")]
    [InlineData("return service.Unrestricted(() => { var outer = 1; return service.Isolated(() => outer); });")]
    public void AnIsolatedCallbackCannotCaptureLocalsDeclaredOutsideIt(string source)
    {
        var exception = Assert.Throws<ScriptCompilationException>(() => CreateCompiler().Compile<Func<CallbackRestrictionService, int, int>>(source, "service", "offset"));

        Assert.Contains("is declared outside it", exception.Message);
    }

    [Fact]
    public void AnUnrestrictedCallbackStillCapturesLocals()
    {
        using var script = CreateCompiler().Compile<Func<CallbackRestrictionService, int, int>>("var local = 2; return service.Unrestricted(() => local + offset);", "service", "offset");

        Assert.Equal(5, script.Function(new CallbackRestrictionService(), 3));
    }

    [Fact]
    public void APureCallbackReadsAndAssignsItsOwnLocals()
    {
        using var script = CreateCompiler().Compile<Func<CallbackRestrictionService, int, int>>("return service.Pure(() => { var total = service.Value; total = total + offset; return total; });", "service", "offset");

        Assert.Equal(10, script.Function(new CallbackRestrictionService { Value = 7 }, 3));
    }

    [Theory]
    [InlineData("return service.Pure(() => { service.Value = 3; return 1; });")]
    [InlineData("return service.Pure(() => { service.Value += 3; return 1; });")]
    [InlineData("return service.Pure(() => { service.Value++; return 1; });")]
    public void APureCallbackCannotWriteOutsideItsLocals(string source)
    {
        var exception = Assert.Throws<ScriptCompilationException>(() => CreateCompiler().Compile<Func<CallbackRestrictionService, int, int>>(source, "service", "offset"));

        Assert.Contains("may only read", exception.Message);
    }

    [Fact]
    public void APureCallbackCannotAwait()
    {
        var exception = Assert.Throws<ScriptCompilationException>(() => CreateCompiler().Compile<Func<CallbackRestrictionService, Task<int>>>("return await service.PureAsync(async () => await service.ReadAsync());", "service"));

        Assert.Contains("may only read", exception.Message);
    }

    private static SafeCompiler CreateCompiler()
    {
        var types = new TypeRegistry();
        types.Register(typeof(CallbackRestrictionService), TypeAccess.PublicMembers);
        types.Register(typeof(Func<int>));
        types.Register(typeof(Func<ValueTask<int>>));

        return new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });
    }
}
