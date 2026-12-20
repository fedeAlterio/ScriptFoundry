using ScriptFoundry.Tests.Exceptions;

namespace ScriptFoundry.Tests;

public sealed class ConstructorTests
{
    [Fact]
    public void ScriptConstructsTheVector3DDeclaredInTheConsoleProgram()
    {
        var compiler = CreateCompiler();
        using var script = compiler.Compile<Func<Vector3D>>("return new Vector3D(3, 4, 0);");
        var vector = script.Function();

        Assert.Equal(3, vector.X);
        Assert.Equal(4, vector.Y);
        Assert.Equal(0, vector.Z);
        Assert.Equal(5, vector.Length);
        Assert.Equal("ScriptFoundry.Playground.Console", typeof(Vector3D).Assembly.GetName().Name);
        Assert.NotSame(typeof(Task).Assembly, typeof(Vector3D).Assembly);
        Assert.Equal(typeof(Vector3D), vector.GetType());
    }

    [Fact]
    public void ConstructorParametersSupportExpressionsAndTargetTypedNew()
    {
        var compiler = CreateCompiler();
        using var script = compiler.Compile<Func<double, Vector3D>>("Vector3D vector = new(x, x + 1, 0); return vector;", "x");

        var vector = script.Function(3);
        Assert.Equal(3, vector.X);
        Assert.Equal(4, vector.Y);
        Assert.Equal(5, vector.Length);
    }

    [Fact]
    public void ClassConstructorsAcceptNestedAuthorizedStructConstruction()
    {
        var compiler = CreateCompiler();
        using var script = compiler.Compile<Func<VectorDescription>>("return new VectorDescription(\"sample\", new Vector3D(3, 4, 0));");
        var description = script.Function();

        Assert.Equal("sample", description.Name);
        Assert.Equal(5, description.Vector.Length);
        Assert.Equal(typeof(VectorDescription), description.GetType());
    }

    [Fact]
    public void StructAndClassConstructorsWorkInTheSameBatchAssembly()
    {
        var definitions = new[]
        {
            ScriptDefinition.Create<Func<Vector3D>>("vector", "return new Vector3D(3, 4, 0);"),
            ScriptDefinition.Create<Func<double>>("length", "var vector = new Vector3D(3, 4, 0); return vector.Length;"),
            ScriptDefinition.Create<Func<VectorDescription>>("class", "return new VectorDescription(\"batch\", new Vector3D(3, 4, 0));")
        };
        using var batch = CreateCompiler().CompileBatch(definitions, TestContext.Current.CancellationToken);
        var vector = batch.GetFunction<Func<Vector3D>>("vector");
        var description = batch.GetFunction<Func<VectorDescription>>("class");

        Assert.Equal(5, vector().Length);
        Assert.Equal(5, batch.GetFunction<Func<double>>("length")());
        Assert.Equal("batch", description().Name);
        Assert.Same(vector.Method.Module.Assembly, description.Method.Module.Assembly);
    }

    [Fact]
    public void ConstructorsAreRepresentedInTheAstAndRevalidatedForAstCompilation()
    {
        var compiler = CreateCompiler();
        var analysis = compiler.Analyze<Func<Vector3D>>("return new Vector3D(3, 4, 0);");
        var result = Assert.IsType<ReturnNode>(analysis.Ast.Statements[0]);
        var construction = Assert.IsType<ConstructorCallNode>(result.Value);

        Assert.Equal(typeof(Vector3D), construction.Constructor.DeclaringType);
        Assert.Equal(3, construction.Arguments.Count);

        using var script = compiler.Compile<Func<Vector3D>>(analysis.Ast);
        Assert.Equal(5, script.Function().Length);

        var forged = new BlockNode(new StatementNode[]
        {
            new ReturnNode(construction with
            {
                Type = typeof(VectorDescription)
            })
        });

        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<VectorDescription>>(forged));
    }

    [Theory]
    [InlineData("return new Vector3D(3, 4, 0).Length;")]
    [InlineData("return new VectorDescription(\"sample\", new Vector3D(3, 4, 0)).Vector.Length;")]
    public void TypeOnlyRegistrationDoesNotAuthorizeConstructors(string source)
    {
        var configuration = new SafeCompilerConfigurationBuilder()
            .AllowType<Vector3D>()
            .AllowType<VectorDescription>()
            .Build();

        Assert.Throws<ScriptCompilationException>(() => new SafeCompiler(configuration).Compile<Func<double>>(source));
    }

    [Fact]
    public void UnregisteredTypesRemainUnavailableEvenIfTheirAssemblyIsReferenced()
    {
        var configuration = new SafeCompilerConfigurationBuilder()
            .AddDependency(typeof(Vector3D).Assembly)
            .Build();

        Assert.Throws<ScriptCompilationException>(() => new SafeCompiler(configuration).Compile<Func<double>>("return new Vector3D(3, 4, 0).Length;"));
    }

    [Theory]
    [InlineData("return new ScriptFoundry.Tests.PublicMemberService { Field = 1 }.Value;")]
    [InlineData("return new VectorDescription(System.IO.File.ReadAllText(\"no\"), new Vector3D(3, 4, 0)).Vector.Length;")]
    [InlineData("return new System.IO.FileInfo(\"no\").Length;")]
    public void ConstructorSupportPreservesOtherStructuralAndAuthorizationRules(string source)
    {
        var compiler = CreateCompiler();

        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<double>>(source));
    }

    [Fact]
    public void CompilationDoesNotExecuteConstructorBodiesAndRuntimeExceptionsPropagate()
    {
        ConstructorProbe.Calls = 0;
        var compiler = CreateCompiler();
        using var script = compiler.Compile<Func<ConstructorProbe>>("return new ScriptFoundry.Tests.ConstructorProbe(-1);");

        Assert.Equal(0, ConstructorProbe.Calls);
        Assert.Throws<TestServiceException>(() => script.Function());
        Assert.Equal(1, ConstructorProbe.Calls);
    }

    [Fact]
    public void PublicParameterlessClassConstructorsAreSupported()
    {
        var compiler = CreateCompiler();
        using var script = compiler.Compile<Func<int>>("return new ScriptFoundry.Tests.PublicMemberService().Calculate(4);");

        Assert.Equal(8, script.Function());
    }

    private static SafeCompiler CreateCompiler()
    {
        var configuration = new SafeCompilerConfigurationBuilder()
            .AllowType<Vector3D>(TypeAccess.PublicMembers)
            .AllowType<VectorDescription>(TypeAccess.PublicMembers)
            .AllowType<PublicMemberService>(TypeAccess.PublicMembers)
            .AllowType<ConstructorProbe>(TypeAccess.PublicMembers)
            .Build();

        return new SafeCompiler(configuration);
    }
}

public sealed class ConstructorProbe
{
    public static int Calls;

    public ConstructorProbe(int value)
    {
        Calls++;
        if (value < 0)
        {
            throw TestServiceException.CreateFailure();
        }

        Value = value;
    }

    public ConstructorProbe(int value, int extra = 0)
    {
        Calls++;
        Value = value + extra;
    }

    public int Value { get; }
}
