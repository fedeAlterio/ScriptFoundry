using ScriptFoundry.Tests.Helpers;

namespace ScriptFoundry.Tests;

public sealed class LocalFunctionAndLoopTests
{
    [Fact]
    public void LocalFunctionsReturningValuesCompileAndRun()
    {
        using var script = new SafeCompiler().Compile<Func<int, int>>("""
            int Twice(int value) => value * 2;
            double Half(double value)
            {
                return value / 2;
            }

            return Twice(x) + (int)Half(Twice(1));
            """, "x");

        Assert.Equal(7, script.Function(3));
    }

    [Fact]
    public void VoidLocalFunctionsCalledInsideAForLoopShareTheCallerVariables()
    {
        using var script = new SafeCompiler().Compile<Func<int, int>>("""
            var total = 0;
            void Add(int amount)
            {
                total += amount * 2;
            }

            for (var i = 1; i <= x; i++)
            {
                Add(i);
            }

            return total;
            """, "x");

        Assert.Equal(12, script.Function(3));
    }

    [Fact]
    public void WhileLoopsSupportBreakAndContinue()
    {
        using var script = new SafeCompiler().Compile<Func<int, int>>("""
            var total = 0;
            var i = 0;
            while (true)
            {
                i++;
                if (i > x)
                {
                    break;
                }

                if (i % 2 == 0)
                {
                    continue;
                }

                total += i;
            }

            return total;
            """, "x");

        Assert.Equal(9, script.Function(5));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(5, 5)]
    public void DoWhileLoopsRunTheirBodyBeforeCheckingTheCondition(int input, int expected)
    {
        using var script = new SafeCompiler().Compile<Func<int, int>>("""
            var count = 0;
            do
            {
                count++;
            }
            while (count < x);

            return count;
            """, "x");

        Assert.Equal(expected, script.Function(input));
    }

    [Fact]
    public void DoWhileLoopsSupportBreakAndContinue()
    {
        using var script = new SafeCompiler().Compile<Func<int, int>>("""
            var total = 0;
            var i = 0;
            do
            {
                i++;
                if (i % 2 == 0)
                {
                    continue;
                }

                if (i > x)
                {
                    break;
                }

                total += i;
            }
            while (i < 100);

            return total;
            """, "x");

        Assert.Equal(9, script.Function(5));
    }

    [Fact]
    public void AnalysisExposesDoWhileLoops()
    {
        var analysis = new SafeCompiler().Analyze<Func<int, int>>("var i = 0; do { i++; } while (i < x); return i;", "x");
        var loop = Assert.Single(ScriptAst.NodesInSourceOrder(analysis.Ast).OfType<DoWhileNode>());

        Assert.IsType<BinaryNode>(loop.Condition);
        Assert.IsType<BlockNode>(loop.Body);
    }

    [Fact]
    public void RecursiveLocalFunctionsRunWithinTheCallDepthLimit()
    {
        using var script = CompilerWithLimits(steps: 1_000, depth: 16).Compile<Func<int, int>>("""
            int Sum(int n)
            {
                if (n == 0)
                {
                    return 0;
                }

                return n + Sum(n - 1);
            }

            return Sum(x);
            """, "x");

        Assert.Equal(55, script.Function(10));
        Assert.Throws<ScriptExecutionLimitExceededException>(() => script.Function(100));
    }

    [Fact]
    public void UnboundedMutualRecursionStopsAtTheCallDepthLimit()
    {
        using var script = CompilerWithLimits(steps: 1_000_000, depth: 32).Compile<Func<int, int>>("""
            int Ping(int n) => Pong(n + 1);
            int Pong(int n) => Ping(n + 1);
            return Ping(x);
            """, "x");

        var exception = Assert.Throws<ScriptExecutionLimitExceededException>(() => script.Function(0));
        Assert.Contains("32", exception.Message);
    }

    [Theory]
    [InlineData("while (true) { } return 0;")]
    [InlineData("for (;;) { } return 0;")]
    [InlineData("do { } while (true); return 0;")]
    [InlineData("var i = 0; do { if (i >= 0) { continue; } } while (true); return i;")]
    [InlineData("var i = 0; while (i >= 0) { i = i * 1; } return i;")]
    [InlineData("void Spin() { while (true) { } } Spin(); return 0;")]
    public void EndlessLoopsStopAtTheStepLimit(string source)
    {
        using var script = CompilerWithLimits(steps: 1_000, depth: 16).Compile<Func<int, int>>(source, "x");

        Assert.Throws<ScriptExecutionLimitExceededException>(() => script.Function(0));
    }

    [Fact]
    public void EveryInvocationStartsWithAFreshStepBudget()
    {
        using var script = CompilerWithLimits(steps: 1_000, depth: 16).Compile<Func<int, int>>("var total = 0; for (var i = 0; i < x; i++) { total++; } return total;", "x");

        Assert.Equal(600, script.Function(600));
        Assert.Equal(600, script.Function(600));
        Assert.Throws<ScriptExecutionLimitExceededException>(() => script.Function(1_001));
    }

    [Fact]
    public void LocalFunctionsReadAuthorizedMembersOfTheCaller()
    {
        var (compiler, _, _, _) = CompilerTestHelpers.CreateCompilerContext();
        using var script = compiler.Compile<Func<TestService, int>>("int Calculated(int value) => service.Calculate(value); return Calculated(2) + Calculated(3);", "service");

        Assert.Equal(10, script.Function(new TestService()));
    }

    [Fact]
    public async Task AsyncScriptsCanAwaitBetweenLocalFunctionCallsInsideLoops()
    {
        var (compiler, _, _, _) = CompilerTestHelpers.CreateCompilerContext();
        using var script = compiler.Compile<Func<TestService, Task<int>>>("""
            var total = 0;
            void Add(int value)
            {
                total += value;
            }

            for (var i = 0; i < 3; i++)
            {
                Add(await service.CalculateAsync(i));
            }

            return total;
            """, "service");

        Assert.Equal(9, await script.Function(new TestService()));
    }

    [Fact]
    public void NestedLocalFunctionsKeepTheirOwnCallDepth()
    {
        using var script = CompilerWithLimits(steps: 1_000, depth: 3).Compile<Func<int, int>>("""
            int Outer(int value)
            {
                int Inner(int item) => item + 1;
                return Inner(value) + Inner(value);
            }

            return Outer(x);
            """, "x");

        Assert.Equal(4, script.Function(1));
    }

    [Fact]
    public void AnalysisExposesLocalFunctionsLoopsAndTheirBodies()
    {
        var (compiler, _, _, _) = CompilerTestHelpers.CreateCompilerContext();
        var analysis = compiler.Analyze<Func<TestService, int>>("int Read() => service.Value; var total = 0; for (var i = 0; i < 2; i++) { total += Read(); } return total;", "service");
        var nodes = ScriptAst.NodesInSourceOrder(analysis.Ast);

        Assert.Contains(nodes, node => node is LocalFunctionDeclarationNode { Name: "Read" });
        Assert.Contains(nodes, node => node is LocalFunctionCallNode { Name: "Read" });
        Assert.Contains(nodes, node => node is ForNode);
        Assert.Contains(nodes, node => node is PropertyAccessNode { Property.Name: nameof(TestService.Value) });
    }

    [Fact]
    public void BatchScriptsWithContextMembersInScopeCanUseThemInsideLocalFunctions()
    {
        using var schema = ScriptContextSchema.Create(new ScriptContextSchemaConfiguration
        {
            ContextBaseType = typeof(SchemaTestContext),
            Variables = [new ScriptVariableDefinition("score", typeof(double)) { Slot = 0 }, new ScriptVariableDefinition("player.target", typeof(double), true)],
            RootMembersAreContextMembers = true,
            Functions = [new ScriptContextFunctionDefinition("scale", [new ScriptParameter("value", typeof(double))], typeof(double))]
        });
        var types = new TypeRegistry();
        types.Register(typeof(SchemaTestContext), TypeAccess.PublicMembers);
        foreach (var type in schema.Types)
        {
            types.Register(type, TypeAccess.PublicMembers);
        }

        var signature = typeof(Func<,,>).MakeGenericType(schema.ContextType, typeof(bool), typeof(double));
        const string source = "double Scaled(double value) => Functions.scale(value); void Write() { player.target = Scaled(score); } var total = 0.0; for (var i = 0; i < 2; i++) { total += Scaled(score); } Write(); return previous ? total : 0;";
        using var batch = new SafeCompiler(new SafeCompilerConfiguration { Types = types })
            .CompileBatch([ScriptDefinition.Create("read", source, signature, "context", "previous").WithFirstParameterMembersInScope()], TestContext.Current.CancellationToken);
        var values = new SchemaTestContext(21);
        var nodes = ScriptAst.NodesInSourceOrder(batch.Analyses["read"].Ast);

        Assert.Equal(420.0, batch.Functions["read"].DynamicInvoke(schema.CreateContext(values), true));
        Assert.Equal(210.0, values.Written);
        Assert.Contains(nodes, node => node is AssignmentNode { Target: PropertyAccessNode target } && schema.VariableAccessedBy(target.Property)?.Path == "player.target");
        Assert.Contains(nodes, node => node is MethodCallNode call && schema.FunctionNameCalledBy(call.Method) == "scale");
    }

    [Theory]
    [InlineData("var __scriptFoundryExecutedSteps = 0; return 0;")]
    [InlineData("int Local(int __scriptFoundryCallDepth) => 0; return Local(1);")]
    [InlineData("int Local(ref int value) => value; var x = 0; return Local(ref x);")]
    [InlineData("int Local(int value = 1) => value; return Local();")]
    [InlineData("T Local<T>(T value) => value; return Local(1);")]
    [InlineData("async void Local() { } Local(); return 0;")]
    [InlineData("int x = 0, y = 0; for (x = 0; x < 1; x++) { } return y;")]
    [InlineData("for (int a = 0, b = 0; a < 1; a++) { } return 0;")]
    [InlineData("int Local() => 0; var f = Local; return 0;")]
    public void UnsupportedLocalFunctionAndLoopFormsAreRejected(string source)
    {
        Assert.Throws<ScriptCompilationException>(() => new SafeCompiler().Compile<Func<int>>(source));
    }

    [Fact]
    public void ScriptsWithoutLoopsOrLocalFunctionsGenerateTheSameCodeAsBefore()
    {
        using var script = new SafeCompiler().Compile<Func<int, int>>("var y = x + 1; return y;", "x");

        Assert.DoesNotContain("__scriptFoundry", script.GeneratedSource);
    }

    private static SafeCompiler CompilerWithLimits(long steps, int depth)
    {
        return new SafeCompiler(new SafeCompilerConfiguration
        {
            Options = new SafeCompilerOptions
            {
                MaxLoopIterationsAndLocalFunctionCalls = steps,
                MaxLocalFunctionCallDepth = depth
            }
        });
    }
}
