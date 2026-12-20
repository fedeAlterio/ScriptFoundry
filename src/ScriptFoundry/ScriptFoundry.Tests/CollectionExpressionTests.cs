namespace ScriptFoundry.Tests;

public sealed class CollectionExpressionService
{
    public string Join(IReadOnlyList<string> values)
    {
        return string.Join(",", values);
    }

    public double Sum(IReadOnlyList<double> values)
    {
        return values.Sum();
    }

    public int CountList(List<string> values)
    {
        return values.Count;
    }
}

public sealed class CollectionExpressionTests
{
    [Fact]
    public void ACollectionExpressionBecomesTheReadOnlyListTheHostExpects()
    {
        using var script = CreateCompiler().Compile<Func<CollectionExpressionService, string>>("var name = \"b\"; return service.Join([\"a\", name, \"c\"]);", "service");

        Assert.Equal("a,b,c", script.Function(new CollectionExpressionService()));
    }

    [Fact]
    public void ElementsAreConvertedToTheTargetElementType()
    {
        using var script = CreateCompiler().Compile<Func<CollectionExpressionService, double>>("return service.Sum([1, 2.5]);", "service");

        Assert.Equal(3.5, script.Function(new CollectionExpressionService()));
    }

    [Fact]
    public void AnEmptyCollectionExpressionAndALocalOfInterfaceTypeWork()
    {
        using var empty = CreateCompiler().Compile<Func<CollectionExpressionService, string>>("return service.Join([]);", "service");
        using var local = CreateCompiler().Compile<Func<CollectionExpressionService, string>>("System.Collections.Generic.IReadOnlyList<string> values = [\"x\", \"y\"]; return service.Join(values);", "service");

        Assert.Equal(string.Empty, empty.Function(new CollectionExpressionService()));
        Assert.Equal("x,y", local.Function(new CollectionExpressionService()));
    }

    [Theory]
    [InlineData("System.Collections.Generic.IReadOnlyList<string> first = [\"a\"]; return service.Join([.. first, \"b\"]);")]
    [InlineData("return service.CountList([\"a\"]).ToString();")]
    [InlineData("string[] values = [\"a\"]; return service.Join(values);")]
    [InlineData("System.Collections.Generic.IList<string> values = [\"a\"]; return service.Join((System.Collections.Generic.IReadOnlyList<string>)values);")]
    public void SpreadsAndTargetsBuiltWithAddAreRejected(string source)
    {
        Assert.Throws<ScriptCompilationException>(() => CreateCompiler().Compile<Func<CollectionExpressionService, string>>(source, "service"));
    }

    [Fact]
    public void TheAstExposesTheElementsInSourceOrder()
    {
        var analysis = CreateCompiler().Analyze<Func<CollectionExpressionService, string>>("return service.Join([\"a\", \"b\"]);", "service");
        var constants = ScriptAst.NodesInSourceOrder(analysis.Ast).OfType<ConstantNode>().Select(constant => constant.Value);

        Assert.Single(ScriptAst.NodesInSourceOrder(analysis.Ast).OfType<CollectionNode>());
        Assert.Equal(new object?[] { "a", "b" }, constants);
    }

    private static SafeCompiler CreateCompiler()
    {
        var types = new TypeRegistry();
        types.Register(typeof(CollectionExpressionService), TypeAccess.PublicMembers);
        types.Register(typeof(IReadOnlyList<string>));
        types.Register(typeof(IReadOnlyList<double>));
        types.Register(typeof(List<string>));

        return new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });
    }
}
