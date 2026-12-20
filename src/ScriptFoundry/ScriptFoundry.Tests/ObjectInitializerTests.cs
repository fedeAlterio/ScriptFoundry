namespace ScriptFoundry.Tests;

public sealed record InitializedSettings
{
    public required string Name { get; init; }

    public int Count { get; init; } = 2;

    public bool Enabled { get; set; }

    public InitializedChild Child { get; init; } = new();

    public int Hidden { get; internal init; }
}

public sealed class InitializedChild
{
    public int Value { get; set; }
}

public sealed class ObjectInitializerTests
{
    [Fact]
    public void InitOnlyRequiredAndSettablePropertiesAreAssignedInTheInitializer()
    {
        using var script = CreateCompiler().Compile<Func<InitializedSettings>>("return new ScriptFoundry.Tests.InitializedSettings { Name = \"a\", Count = 5, Enabled = true };");
        var settings = script.Function();

        Assert.Equal(("a", 5, true), (settings.Name, settings.Count, settings.Enabled));
    }

    [Fact]
    public void PropertiesLeftOutKeepTheirDefaults()
    {
        using var script = CreateCompiler().Compile<Func<InitializedSettings>>("var name = \"b\"; return new ScriptFoundry.Tests.InitializedSettings { Name = name + \"!\" };");

        Assert.Equal(("b!", 2, false), (script.Function().Name, script.Function().Count, script.Function().Enabled));
    }

    [Fact]
    public void AMissingRequiredMemberIsACompilationError()
    {
        Assert.Throws<ScriptCompilationException>(() => CreateCompiler().Compile<Func<InitializedSettings>>("return new ScriptFoundry.Tests.InitializedSettings { Count = 1 };"));
    }

    [Theory]
    [InlineData("return new ScriptFoundry.Tests.InitializedSettings { Name = \"a\", Hidden = 1 };")]
    [InlineData("return new ScriptFoundry.Tests.InitializedSettings { Name = \"a\", Child = { Value = 1 } };")]
    [InlineData("var settings = new ScriptFoundry.Tests.InitializedSettings { Name = \"a\" }; settings.Count = 3; return settings;")]
    public void UnregisteredNestedAndOutOfInitializerAssignmentsAreRejected(string source)
    {
        Assert.Throws<ScriptCompilationException>(() => CreateCompiler().Compile<Func<InitializedSettings>>(source));
    }

    [Fact]
    public void CollectionInitializersAreRejected()
    {
        Assert.Throws<ScriptCompilationException>(() => CreateCompiler().Compile<Func<int>>("var values = new System.Collections.Generic.List<int> { 1 }; return values.Count;"));
    }

    [Fact]
    public void TheAstExposesTheInitializerValuesInSourceOrder()
    {
        var analysis = CreateCompiler().Analyze<Func<InitializedSettings>>("return new ScriptFoundry.Tests.InitializedSettings { Name = \"a\", Count = 5 };");
        var result = Assert.IsType<ReturnNode>(analysis.Ast.Statements[0]);
        var construction = Assert.IsType<ConstructorCallNode>(result.Value);
        var constants = ScriptAst.NodesInSourceOrder(analysis.Ast).OfType<ConstantNode>().Select(constant => constant.Value);

        Assert.Equal(["Name", "Count"], construction.Initializers.Select(initializer => initializer.Property.Name));
        Assert.Equal(new object?[] { "a", 5 }, constants);
    }

    [Fact]
    public void AForgedInitializerOfAnUnregisteredPropertyIsRejectedWhenCompilingTheAst()
    {
        var analysis = CreateCompiler().Analyze<Func<InitializedSettings>>("return new ScriptFoundry.Tests.InitializedSettings { Name = \"a\" };");
        var result = (ReturnNode)analysis.Ast.Statements[0];
        var construction = (ConstructorCallNode)result.Value!;
        var forgedConstruction = construction with
        {
            Initializers = [.. construction.Initializers, new PropertyInitializerNode(typeof(InitializedSettings).GetProperty(nameof(InitializedSettings.Hidden))!, new ConstantNode(1, typeof(int)))]
        };
        var forged = new BlockNode([new ReturnNode(forgedConstruction)]);

        Assert.ThrowsAny<ScriptFoundryException>(() => CreateCompiler().Compile<Func<InitializedSettings>>(forged));
    }

    private static SafeCompiler CreateCompiler()
    {
        var types = new TypeRegistry();
        types.Register(typeof(InitializedSettings), TypeAccess.PublicMembers);
        types.Register(typeof(InitializedChild), TypeAccess.PublicMembers);

        return new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });
    }
}
