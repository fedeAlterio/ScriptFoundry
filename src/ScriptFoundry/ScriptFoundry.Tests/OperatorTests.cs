namespace ScriptFoundry.Tests;

public sealed class OperatorTests
{
    [Theory]
    [InlineData("return left + right;", 5, 7, 9)]
    [InlineData("left += right; return left;", 5, 7, 9)]
    [InlineData("return -left;", -1, -2, -3)]
    [InlineData("return ++left;", 2, 3, 4)]
    [InlineData("var previous = left++; return previous;", 1, 2, 3)]
    [InlineData("left++; return left;", 2, 3, 4)]
    public void AuthorizedVectorOperatorsWork(string source, double x, double y, double z)
    {
        var compiler = CreateCompiler();
        using var script = compiler.Compile<Func<Vector3D, Vector3D, Vector3D>>(source, "left", "right");
        var result = script.Function(new Vector3D(1, 2, 3), new Vector3D(4, 5, 6));

        Assert.Equal(x, result.X);
        Assert.Equal(y, result.Y);
        Assert.Equal(z, result.Z);
    }

    [Fact]
    public void OperatorsWorkInBatchAndWhenCompilingTheAst()
    {
        var compiler = CreateCompiler();
        const string source = "return new Vector3D(1, 2, 3) + new Vector3D(4, 5, 6);";
        var definitions = new[]
        {
            ScriptDefinition.Create<Func<Vector3D>>("sum", source)
        };

        using var batch = compiler.CompileBatch(definitions, TestContext.Current.CancellationToken);
        Assert.Equal(5, batch.GetFunction<Func<Vector3D>>("sum")().X);
        var analysis = compiler.Analyze<Func<Vector3D>>(source);
        using var script = compiler.Compile<Func<Vector3D>>(analysis.Ast);
        Assert.Equal(9, script.Function().Z);
    }

    [Fact]
    public void TypeOnlyRegistrationDoesNotAuthorizeOperatorsOrForgedAst()
    {
        var configuration = new SafeCompilerConfigurationBuilder()
            .AllowType<Vector3D>()
            .Build();

        var compiler = new SafeCompiler(configuration);
        const string source = "return left + right;";
        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<Vector3D, Vector3D, Vector3D>>(source, "left", "right"));
        var analysis = CreateCompiler().Analyze<Func<Vector3D, Vector3D, Vector3D>>(source, "left", "right");
        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<Vector3D, Vector3D, Vector3D>>(analysis.Ast, "left", "right"));
    }

    [Fact]
    public void AnIndividualOperatorCanBeAuthorizedWithoutExposingOtherMembers()
    {
        var addition = typeof(Vector3D).GetMethod("op_Addition")!;
        var configuration = new SafeCompilerConfigurationBuilder()
            .AllowType<Vector3D>()
            .AllowMethod(addition)
            .Build();

        var compiler = new SafeCompiler(configuration);
        using var script = compiler.Compile<Func<Vector3D, Vector3D, Vector3D>>("return left + right;", "left", "right");
        Assert.Equal(5, script.Function(new Vector3D(1, 2, 3), new Vector3D(4, 5, 6)).X);
        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<Vector3D, Vector3D>>("return -value;", "value"));
    }

    [Fact]
    public void AuthorizedClassOperatorsWork()
    {
        var configuration = new SafeCompilerConfigurationBuilder()
            .AllowType<DangerousValue>(TypeAccess.PublicMembers)
            .Build();

        var compiler = new SafeCompiler(configuration);
        using var script = compiler.Compile<Func<DangerousValue, DangerousValue, DangerousValue>>("return left + right;", "left", "right");
        var value = new DangerousValue();
        Assert.Same(value, script.Function(value, new DangerousValue()));
        using var conversion = compiler.Compile<Func<DangerousValue, int>>("return value;", "value");
        Assert.Equal(42, conversion.Function(value));
    }

    [Fact]
    public void ComparisonOperatorsCanReturnAnAllowedTypeDifferentFromTheirOperands()
    {
        using var script = CreateCompiler().Compile<Func<Vector3D, Vector3D, bool>>("return left > right;", "left", "right");
        Assert.True(script.Function(new Vector3D(3, 4, 0), new Vector3D(1, 0, 0)));
        Assert.False(script.Function(new Vector3D(1, 0, 0), new Vector3D(3, 4, 0)));
    }

    private static SafeCompiler CreateCompiler()
    {
        var configuration = new SafeCompilerConfigurationBuilder()
            .AllowType<Vector3D>(TypeAccess.PublicMembers)
            .Build();

        return new SafeCompiler(configuration);
    }
}
