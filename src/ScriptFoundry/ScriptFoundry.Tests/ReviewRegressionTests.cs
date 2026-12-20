using System.Runtime.CompilerServices;

namespace ScriptFoundry.Tests;

public sealed class RegressionArgumentService
{
    private int _counter;

    public int this[int a, int b] => a - b;

    public int Next()
    {
        return ++_counter;
    }

    public int PairNumber(int a, int b)
    {
        return a * 10 + b;
    }

    public string Pair(int a, int b)
    {
        return a + "," + b;
    }

    public string DescribeNullable(int? count = 5, ArgumentLoudness? loudness = ArgumentLoudness.Quiet)
    {
        return count + ":" + loudness;
    }

    public long DescribeDefaultStruct(DateTime when = default)
    {
        return when.Ticks;
    }

    public bool DescribeDefaultToken(CancellationToken token = default)
    {
        return token.CanBeCanceled;
    }

    public bool DescribeNaN(double ratio = double.NaN)
    {
        return double.IsNaN(ratio);
    }

    public string DescribeSmallNegatives(sbyte small = -1, short medium = -3, RegressionSmallKind kind = RegressionSmallKind.Below)
    {
        return small + ":" + medium + ":" + kind;
    }

    public Func<int> Keep(Func<int> body)
    {
        return body;
    }

    public string Caller([CallerMemberName] string name = "")
    {
        return name;
    }
}

public enum RegressionSmallKind : short
{
    Below = -2,
    Zero = 0
}

public interface IRestrictedRunner
{
    int Run([ScriptCallbackRestriction(CapturesOnlyScriptParametersAndContext = true)] Func<int> body);
}

public sealed class RestrictedRunner : IRestrictedRunner
{
    public int Run(Func<int> body)
    {
        return body();
    }
}

public class ConstrainedSchemaContext<TVariables> : SchemaTestContext where TVariables : class
{
    public ConstrainedSchemaContext(SchemaTestContext source) : base(source)
    {
    }
}

public interface IGenericSchemaContext<TVariables>
{
}

public sealed class ReviewRegressionTests
{
    [Theory]
    [InlineData("return service.PairNumber(b: service.Next(), a: service.Next());")]
    [InlineData("int F(int a, int b) { return a - b; } return F(b: 1, a: 5);")]
    [InlineData("return service[b: 1, a: 5];")]
    public void NamedArgumentsOutOfParameterOrderAreRejected(string source)
    {
        var exception = Assert.Throws<ScriptCompilationException>(() => CreateArgumentCompiler().Compile<Func<RegressionArgumentService, int>>(source, "service"));

        Assert.Contains("order of the parameters", exception.Message);
    }

    [Fact]
    public void NamedArgumentsInParameterOrderKeepTheWrittenEvaluationOrder()
    {
        using var script = CreateArgumentCompiler().Compile<Func<RegressionArgumentService, string>>("return service.Pair(a: service.Next(), b: service.Next());", "service");

        Assert.Equal("1,2", script.Function(new RegressionArgumentService()));
    }

    [Fact]
    public void NullableStructNaNAndTokenDefaultsAreGeneratedAsTheirValues()
    {
        using var nullable = CreateArgumentCompiler().Compile<Func<RegressionArgumentService, string>>("return service.DescribeNullable();", "service");
        using var structDefault = CreateArgumentCompiler().Compile<Func<RegressionArgumentService, long>>("return service.DescribeDefaultStruct();", "service");
        using var token = CreateArgumentCompiler().Compile<Func<RegressionArgumentService, bool>>("return service.DescribeDefaultToken();", "service");
        using var notANumber = CreateArgumentCompiler().Compile<Func<RegressionArgumentService, bool>>("return service.DescribeNaN();", "service");

        Assert.Equal("5:Quiet", nullable.Function(new RegressionArgumentService()));
        Assert.Equal(0, structDefault.Function(new RegressionArgumentService()));
        Assert.False(token.Function(new RegressionArgumentService()));
        Assert.True(notANumber.Function(new RegressionArgumentService()));
    }

    [Fact]
    public void NegativeSmallIntegerAndEnumDefaultsCompile()
    {
        using var script = CreateArgumentCompiler().Compile<Func<RegressionArgumentService, string>>("return service.DescribeSmallNegatives();", "service");

        Assert.Equal("-1:-3:Below", script.Function(new RegressionArgumentService()));
    }

    [Fact]
    public void AStoredCallbackGetsItsOwnStepBudgetOnEveryRun()
    {
        using var script = CreateArgumentCompiler().Compile<Func<RegressionArgumentService, Func<int>>>("var outer = 0; while (outer < 10) { outer++; } return service.Keep(() => { var total = 0; for (var i = 0; i < 1000; i++) { total++; } return total; });", "service");
        var body = script.Function(new RegressionArgumentService());

        var totals = Enumerable.Range(0, 300).Select(_ => body()).ToArray();

        Assert.All(totals, total => Assert.Equal(1000, total));
    }

    [Fact]
    public void ParametersFilledByTheCallerAreNotCallable()
    {
        Assert.Throws<ScriptCompilationException>(() => CreateArgumentCompiler().Compile<Func<RegressionArgumentService, string>>("return service.Caller();", "service"));
    }

    [Theory]
    [InlineData("return service.Pure(() => { var t = 0; for (var i = 0; i < 3; i++) { t += i; } return t; });", 3)]
    [InlineData("return service.Isolated(() => { var t = 0; while (t < 3) { t++; } return t; });", 3)]
    [InlineData("return service.Pure(() => { int G(int v) { return v + 1; } return G(1); });", 2)]
    public void RestrictedCallbacksMayLoopAndDeclareLocalFunctions(string source, int expected)
    {
        using var script = CreateCallbackCompiler().Compile<Func<CallbackRestrictionService, int, int>>(source, "service", "offset");

        Assert.Equal(expected, script.Function(new CallbackRestrictionService(), 0));
    }

    [Fact]
    public void AnIsolatedCallbackCannotUseAScriptParameterThatTheScriptReassigns()
    {
        var exception = Assert.Throws<ScriptCompilationException>(() => CreateCallbackCompiler().Compile<Func<CallbackRestrictionService, int, int>>("offset = service.Value + 40; return service.Isolated(() => offset + 1);", "service", "offset"));

        Assert.Contains("never reassigned", exception.Message);
    }

    [Fact]
    public void AReadOnlyCallbackCannotStartAnAwaitableHostCallWithoutAwaitingIt()
    {
        var exception = Assert.Throws<ScriptCompilationException>(() => CreateCallbackCompiler().Compile<Func<CallbackRestrictionService, int, int>>("return service.Pure(() => { service.ReadAsync(); return 1; });", "service", "offset"));

        Assert.Contains("may only read", exception.Message);
    }

    [Theory]
    [InlineData("var x = 0; int Inc() { x = x + 1; return x; } service.Pure(() => Inc()); return x;")]
    [InlineData("int Write() { service.Value = 99; return 1; } service.Pure(() => Write()); return service.Value;")]
    [InlineData("int Start() { service.ReadAsync(); return 1; } return service.Pure(() => Start());")]
    public void AReadOnlyCallbackCannotCallALocalFunctionDeclaredOutsideIt(string source)
    {
        var exception = Assert.Throws<ScriptCompilationException>(() => CreateCallbackCompiler().Compile<Func<CallbackRestrictionService, int, int>>(source, "service", "offset"));

        Assert.Contains("may only read", exception.Message);
    }

    [Fact]
    public void ARestrictionDeclaredOnTheInterfaceAppliesToTheImplementation()
    {
        var types = new TypeRegistry();
        types.Register(typeof(RestrictedRunner), TypeAccess.PublicMembers);
        types.Register(typeof(Func<int>));
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });

        var exception = Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<RestrictedRunner, int>>("var local = 1; return runner.Run(() => local);", "runner"));

        Assert.Contains("is declared outside it", exception.Message);
    }

    [Theory]
    [InlineData(typeof(ConstrainedSchemaContext<>))]
    [InlineData(typeof(IGenericSchemaContext<>))]
    public void GenericContextBaseTypesWithConstraintsOrWithoutAClassBaseAreRejected(Type contextBaseType)
    {
        Assert.ThrowsAny<ArgumentException>(() => ScriptContextSchema.Create(new ScriptContextSchemaConfiguration
        {
            ContextBaseType = contextBaseType,
            Variables = [new ScriptVariableDefinition("quantity", typeof(double))]
        }));
    }

    private static SafeCompiler CreateArgumentCompiler()
    {
        var types = new TypeRegistry();
        types.Register(typeof(RegressionArgumentService), TypeAccess.PublicMembers);
        types.Register(typeof(ArgumentLoudness));
        types.Register(typeof(DateTime));
        types.Register(typeof(CancellationToken));
        types.Register(typeof(RegressionSmallKind));
        types.Register(typeof(Func<int>));

        return new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });
    }

    private static SafeCompiler CreateCallbackCompiler()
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
