using ScriptFoundry.Tests.Extensions;

namespace ScriptFoundry.Tests;

public sealed class ExtensionMethodTests
{
    [Fact]
    public void AnAuthorizedExtensionMethodIsCalledWithTheDotSyntax()
    {
        var configuration = new SafeCompilerConfigurationBuilder()
            .AllowExtensionMethods(typeof(PriceExtensions), nameof(PriceExtensions.WithVat))
            .Build();

        using var script = new SafeCompiler(configuration).Compile<Func<double, double>>("return price.WithVat(0.5);", "price");

        Assert.Equal(150, script.Function(100));
        Assert.Contains("PriceExtensions.@WithVat(", script.GeneratedSource);
    }

    [Fact]
    public void AnExtensionMethodLeftOutOfTheAuthorizationIsRejected()
    {
        var configuration = new SafeCompilerConfigurationBuilder()
            .AllowExtensionMethods(typeof(PriceExtensions), nameof(PriceExtensions.WithVat))
            .Build();

        Assert.Throws<ScriptCompilationException>(() => new SafeCompiler(configuration).Compile<Func<double, double>>("return price.Halved();", "price"));
    }

    [Fact]
    public void ExtensionMethodsOfAClassThatIsNotAuthorizedAreNotInScope()
    {
        Assert.Throws<ScriptCompilationException>(() => new SafeCompiler().Compile<Func<double, double>>("return price.WithVat(0.5);", "price"));
    }

    [Fact]
    public void AuthorizingAnExtensionClassWithPublicMembersBringsAllItsExtensionMethodsIntoScope()
    {
        var configuration = new SafeCompilerConfigurationBuilder()
            .AllowType(typeof(PriceExtensions), TypeAccess.PublicMembers)
            .Build();

        using var script = new SafeCompiler(configuration).Compile<Func<double, double>>("return price.Halved().WithVat(1);", "price");

        Assert.Equal(100, script.Function(100));
    }

    [Fact]
    public void TheSameExtensionMethodInTwoAuthorizedClassesIsAnAmbiguousCall()
    {
        var configuration = new SafeCompilerConfigurationBuilder()
            .AllowExtensionMethods(typeof(PriceExtensions))
            .AllowExtensionMethods(typeof(OtherPriceExtensions))
            .Build();

        var exception = Assert.Throws<ScriptCompilationException>(() => new SafeCompiler(configuration).Compile<Func<double, double>>("return price.WithVat(0.5);", "price"));

        Assert.Contains(exception.Diagnostics.Items, diagnostic => diagnostic.Id == "CS0121");
    }

    [Fact]
    public void TheAstShowsAnExtensionCallAsAStaticCallWithTheReceiverFirst()
    {
        var configuration = new SafeCompilerConfigurationBuilder()
            .AllowExtensionMethods(typeof(PriceExtensions))
            .Build();

        var analysis = new SafeCompiler(configuration).Analyze<Func<double, double>>("return price.WithVat(0.5);", "price");
        var result = Assert.IsType<ReturnNode>(Assert.Single(analysis.Ast.Statements));
        var call = Assert.IsType<MethodCallNode>(result.Value);

        Assert.Null(call.Target);
        Assert.Equal(typeof(PriceExtensions), call.Method.DeclaringType);
        Assert.IsType<VariableReferenceNode>(call.Arguments[0]);
        Assert.Equal(2, call.Arguments.Count);
    }

    [Fact]
    public void AuthorizedLinqOperatorsWorkWithCallbacks()
    {
        using var script = CreateLinqCompiler(new SafeCompilerOptions()).Compile<Func<IReadOnlyList<double>, double>>("""
            return prices
                .Where(price => price > 10)
                .Select(price => price * 2)
                .Sum();
            """, "prices");

        Assert.Equal(100, script.Function([5, 20, 30]));
    }

    [Fact]
    public void LinqOperatorsThatAreNotAuthorizedAreRejected()
    {
        var compiler = CreateLinqCompiler(new SafeCompilerOptions());

        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<IReadOnlyList<double>, double>>("return prices.OrderBy(price => price).Sum();", "prices"));
    }

    [Fact]
    public void EveryCallbackInvocationCountsAStep()
    {
        var compiler = CreateLinqCompiler(new SafeCompilerOptions
        {
            MaxLoopIterationsAndLocalFunctionCalls = 1_000
        });
        using var script = compiler.Compile<Func<IReadOnlyList<double>, double>>("return prices.Where(price => price > 0).Sum();", "prices");

        Assert.Equal(500, script.Function(Enumerable.Repeat(1.0, 500).ToArray()));
        Assert.Throws<ScriptExecutionLimitExceededException>(() => script.Function(Enumerable.Repeat(1.0, 2_000).ToArray()));
    }

    [Fact]
    public void AllowingExtensionMethodsOfAClassWithoutThemIsRejected()
    {
        Assert.ThrowsAny<ArgumentException>(() => new SafeCompilerConfigurationBuilder().AllowExtensionMethods(typeof(NotAnExtensionClass)));
    }

    [Fact]
    public void AllowingAnExtensionMethodNameTheClassDoesNotDeclareIsRejected()
    {
        Assert.ThrowsAny<ArgumentException>(() => new SafeCompilerConfigurationBuilder().AllowExtensionMethods(typeof(PriceExtensions), "Missing"));
    }

    private static SafeCompiler CreateLinqCompiler(SafeCompilerOptions options)
    {
        var configuration = new SafeCompilerConfigurationBuilder()
            .AllowExtensionMethods(typeof(Enumerable), nameof(Enumerable.Where), nameof(Enumerable.Select), nameof(Enumerable.Sum))
            .AllowType<IEnumerable<double>>()
            .AllowType<IReadOnlyList<double>>()
            .AllowType<Func<double, bool>>()
            .AllowType<Func<double, double>>()
            .WithOptions(options)
            .Build();

        return new SafeCompiler(configuration);
    }
}
