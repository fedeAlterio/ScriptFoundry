namespace ScriptFoundry.Tests;

public enum ArgumentLoudness
{
    Quiet,
    Loud
}

public sealed class ArgumentDefaultsService
{
    public string Describe(string name, int count = 3, bool loud = false)
    {
        return name + ":" + count + ":" + loud;
    }

    public string DescribeOptionalValues(string? label = null, ArgumentLoudness loudness = ArgumentLoudness.Loud, double offset = -1.5)
    {
        return (label ?? "none") + ":" + loudness + ":" + offset.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}

public sealed class ArgumentDefaultsItem
{
    public ArgumentDefaultsItem(string name, int count = 4)
    {
        Name = name;
        Count = count;
    }

    public string Name { get; }

    public int Count { get; }
}

public sealed class ArgumentOverloadsItem
{
    public ArgumentOverloadsItem(int value)
    {
        Value = value;
    }

    public ArgumentOverloadsItem(int value, int extra = 0)
    {
        Value = value + extra;
    }

    public int Value { get; }
}

public sealed class NamedAndDefaultArgumentTests
{
    [Fact]
    public void OmittedArgumentsTakeTheParameterDefaults()
    {
        using var script = CreateCompiler().Compile<Func<ArgumentDefaultsService, string>>("return service.Describe(\"a\");", "service");

        Assert.Equal("a:3:False", script.Function(new ArgumentDefaultsService()));
    }

    [Fact]
    public void NamedArgumentsInParameterOrderMaySkipDefaultedParameters()
    {
        using var skipping = CreateCompiler().Compile<Func<ArgumentDefaultsService, string>>("return service.Describe(\"a\", loud: true);", "service");
        using var allNamed = CreateCompiler().Compile<Func<ArgumentDefaultsService, string>>("return service.Describe(name: \"b\", count: 5);", "service");

        Assert.Equal("a:3:True", skipping.Function(new ArgumentDefaultsService()));
        Assert.Equal("b:5:False", allNamed.Function(new ArgumentDefaultsService()));
    }

    [Fact]
    public void NullEnumAndNegativeDefaultsAreGeneratedAsTheirValues()
    {
        using var script = CreateCompiler().Compile<Func<ArgumentDefaultsService, string>>("return service.DescribeOptionalValues();", "service");

        Assert.Equal("none:Loud:-1.5", script.Function(new ArgumentDefaultsService()));
    }

    [Fact]
    public void ConstructorsAcceptNamedAndOmittedArguments()
    {
        using var omitted = CreateCompiler().Compile<Func<ArgumentDefaultsItem>>("return new ScriptFoundry.Tests.ArgumentDefaultsItem(\"x\");");
        using var named = CreateCompiler().Compile<Func<ArgumentDefaultsItem>>("return new ScriptFoundry.Tests.ArgumentDefaultsItem(name: \"y\", count: 9);");

        Assert.Equal(("x", 4), (omitted.Function().Name, omitted.Function().Count));
        Assert.Equal(("y", 9), (named.Function().Name, named.Function().Count));
    }

    [Fact]
    public void ParamsParametersRemainRejected()
    {
        var types = new TypeRegistry();
        types.Register(typeof(PublicMemberService), TypeAccess.PublicMembers);
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });

        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<PublicMemberService, int>>("return service.Many(1, 2);", "service"));
    }

    [Fact]
    public void PublicMembersWithOptionalParametersAreCallableWithAndWithoutTheArgument()
    {
        var types = new TypeRegistry();
        types.Register(typeof(PublicMemberService), TypeAccess.PublicMembers);
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });
        using var omitted = compiler.Compile<Func<PublicMemberService, int>>("return service.Optional();", "service");
        using var given = compiler.Compile<Func<PublicMemberService, int>>("return service.Optional(5);", "service");

        Assert.Equal(1, omitted.Function(new PublicMemberService()));
        Assert.Equal(5, given.Function(new PublicMemberService()));
    }

    [Fact]
    public void AnOverloadWithAnOptionalParameterIsChosenAsInCSharp()
    {
        var types = new TypeRegistry();
        types.Register(typeof(ArgumentOverloadsItem), TypeAccess.PublicMembers);
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });
        using var script = compiler.Compile<Func<int>>("return new ScriptFoundry.Tests.ArgumentOverloadsItem(1, 2).Value;");

        Assert.Equal(3, script.Function());
    }

    [Fact]
    public void TheAstHoldsEveryArgumentInParameterOrder()
    {
        var analysis = CreateCompiler().Analyze<Func<ArgumentDefaultsService, string>>("return service.Describe(name: \"a\", loud: true);", "service");
        var result = Assert.IsType<ReturnNode>(analysis.Ast.Statements[0]);
        var call = Assert.IsType<MethodCallNode>(result.Value);

        Assert.Equal(new object?[] { "a", 3, true }, call.Arguments.Select(argument => Assert.IsType<ConstantNode>(argument).Value));
    }

    [Fact]
    public void ExtensionMethodCallsOnAnExpressionAcceptNamedAndOmittedArguments()
    {
        using var named = CreateCompiler().Compile<Func<double, double>>("return (value + 1).Scaled(factor: 5);", "value");
        using var omitted = CreateCompiler().Compile<Func<double, double>>("return (value + 1).Scaled();", "value");

        Assert.Equal(10, named.Function(1));
        Assert.Equal(4, omitted.Function(1));
    }

    private static SafeCompiler CreateCompiler()
    {
        var types = new TypeRegistry();
        types.Register(typeof(ArgumentScalingExtensions), TypeAccess.PublicMembers);
        types.Register(typeof(ArgumentDefaultsService), TypeAccess.PublicMembers);
        types.Register(typeof(ArgumentDefaultsItem), TypeAccess.PublicMembers);
        types.Register(typeof(ArgumentLoudness));

        return new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });
    }
}
