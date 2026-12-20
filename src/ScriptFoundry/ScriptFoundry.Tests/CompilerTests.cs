using System.Reflection;
using System.Runtime.CompilerServices;
using ScriptFoundry.Tests.Configuration;
using ScriptFoundry.Tests.Exceptions;
using ScriptFoundry.Tests.Helpers;

namespace ScriptFoundry.Tests;

public sealed class TestService
{
    public int Value { get; set; }

    public int Hidden { get; set; }

    public static int StaticValue => 7;

    public int Calculate(int x)
    {
        return x * 2;
    }

    public int Calculate(string x)
    {
        return x.Length;
    }

    public Task<int> CalculateAsync(int x)
    {
        return Task.FromResult(x * 3);
    }

    public Task<bool> IsPositiveAsync(int x)
    {
        return Task.FromResult(x > 0);
    }

    public async Task<int> FailAsync(int x)
    {
        await Task.Yield();
        throw TestServiceException.CreateFailure();
    }

    public async Task<int> WaitAsync(CancellationToken token)
    {
        await Task.Delay(TestConfiguration.ServiceDelay, token);

        return 1;
    }

    public async Task NotifyAsync(int value)
    {
        await Task.Yield();
        Value = value;
    }
}

public sealed class DangerousValue
{
    public static implicit operator int(DangerousValue value)
    {
        return 42;
    }

    public static DangerousValue operator +(DangerousValue left, DangerousValue right)
    {
        return left;
    }
}

public sealed class ValueBox<T>
{
    public T Value { get; set; } = default!;
}

public readonly record struct PlanePosition(double X, double Y);

public sealed class CompilerTests
{
    [Fact]
    public void InitOnlyPropertiesOfARegisteredTypeCanBeRead()
    {
        var compiler = new SafeCompiler(new SafeCompilerConfigurationBuilder().AllowType<PlanePosition>(TypeAccess.PublicMembers).Build());

        using var script = compiler.Compile<Func<PlanePosition, double>>("return position.X + position.Y;", "position");

        Assert.Equal(3.0, script.Function(new PlanePosition(1, 2)));
    }

    [Fact]
    public void MultilineIfElseProducesCompiledFuncAndInspectableAst()
    {
        var compiler = new SafeCompiler();
        const string source = "int result = 0; if (x > 10) { result = x * 2; } else { result = x; } return result;";
        var analysis = compiler.Analyze<Func<int, int>>(source, "x");
        Assert.IsType<IfNode>(analysis.Ast.Statements[1]);

        using var script = compiler.Compile<Func<int, int>>(source, "x");
        Assert.Equal(30, script.Function(15));
        Assert.Equal(5, script.Function(5));
        Assert.True(script.Function.Method.Module.Assembly.IsCollectible);
        Assert.Contains("Execute", script.GeneratedSource);
        Assert.False(script.Diagnostics.HasErrors);
    }

    [Theory]
    [InlineData("var total = x; total += 10; total -= 2; total *= 3; total /= 2; total %= 7; ++total; total++; --total; total--; return total;", 2, 1)]
    [InlineData("int total; total = x; if (x < 0) total = 0; else if (x > 10) total = 10; return total;", 12, 10)]
    [InlineData("bool enabled = x > 0 && x < 10; return enabled ? x * 2 : 0;", 3, 6)]
    [InlineData("double price = 10.5; return (int)(price + x);", 2, 12)]
    [InlineData("int y = 0; { int z = x; y = z; } { int z = 2; y += z; } return y;", 3, 5)]
    [InlineData("return (~x & 7) | (x << 1);", 2, 5)]
    [InlineData("return -x + +x;", 2, 0)]
    public void SupportsStatementsAndOperators(string source, int input, int expected)
    {
        using var script = new SafeCompiler().Compile<Func<int, int>>(source, "x");
        Assert.Equal(expected, script.Function(input));
    }

    [Fact]
    public void StringsDecimalsAndDefaultParameterNames()
    {
        using var text = new SafeCompiler().Compile<Func<string, string>>("string suffix = \"\\n\\\"ok\"; return arg0 + suffix;");
        Assert.Equal("x\n\"ok", text.Function("x"));

        using var price = new SafeCompiler().Compile<Func<decimal, decimal>>("decimal total = arg0 * 0.9m; return total;");
        Assert.Equal(9m, price.Function(10m));

        using var nullable = new SafeCompiler().Compile<Func<int?, int>>("return arg0 ?? 2;");
        Assert.Equal(2, nullable.Function(null));
    }

    [Fact]
    public void LiteralRoundTripsAndNullableArithmeticPreserveValues()
    {
        var compiler = new SafeCompiler();
        using var min = compiler.Compile<Func<int>>("return -2147483648;");
        Assert.Equal(int.MinValue, min.Function());

        using var max = compiler.Compile<Func<ulong>>("return 18446744073709551615UL;");
        Assert.Equal(ulong.MaxValue, max.Function());

        using var character = compiler.Compile<Func<char>>("return '\\'';");
        Assert.Equal('\'', character.Function());

        using var nullable = compiler.Compile<Func<int?, int?>>("return arg0 + 2;");
        Assert.Null(nullable.Function(null));
        Assert.Equal(5, nullable.Function(3));

        using var text = compiler.Compile<Func<string, bool>>("return arg0 == null || arg0 == \"x\";");
        Assert.True(text.Function(null!));
    }

    [Fact]
    public void AuthorizedMethodPropertiesAndStaticMembers()
    {
        var (compiler, types, methods, properties) = CompilerTestHelpers.CreateCompilerContext();
        types.Register(typeof(Math));
        methods.Register(typeof(Math).GetMethod(nameof(Math.Abs), [typeof(int)])!);
        properties.Register(typeof(TestService).GetProperty(nameof(TestService.StaticValue))!);
        using var script = compiler.Compile<Func<int, TestService, int>>("service.Value = service.Calculate(x); service.Value += System.Math.Abs(-3); service.Value++; return service.Value + ScriptFoundry.Tests.TestService.StaticValue;", "x", "service");
        Assert.Equal(19, script.Function(4, new()));
    }

    [Fact]
    public async Task AsyncConditionsSequencesAndTaskWithoutResult()
    {
        var (compiler, _, _, _) = CompilerTestHelpers.CreateCompilerContext();
        using var script = compiler.Compile<Func<int, TestService, Task<int>>>("int result = 0; if (await service.IsPositiveAsync(x)) { result = await service.CalculateAsync(x); } await service.NotifyAsync(result); return result;", "x", "service");
        var service = new TestService();
        Assert.Equal(12, await script.Function(4, service));
        Assert.Equal(12, service.Value);
        Assert.Equal(0, await script.Function(-1, service));

        using var notify = compiler.Compile<Func<TestService, Task>>("await service.NotifyAsync(9); return;", "service");
        await notify.Function(service);
        Assert.Equal(9, service.Value);
    }

    [Fact]
    public async Task AsyncExceptionsAndCooperativeCancellationPropagate()
    {
        var (compiler, _, _, _) = CompilerTestHelpers.CreateCompilerContext();
        using var failure = compiler.Compile<Func<TestService, Task<int>>>("return await service.FailAsync(0);", "service");
        await Assert.ThrowsAsync<TestServiceException>(() => failure.Function(new()));
        using var wait = compiler.Compile<Func<TestService, CancellationToken, Task<int>>>("return await service.WaitAsync(token);", "service", "token");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.CancelAfter(TestConfiguration.CooperativeTimeout);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait.Function(new(), cancellation.Token));
    }

    [Theory]
    [InlineData("var type = service.GetType(); return 0;")]
    [InlineData("System.IO.File.Delete(\"test.txt\"); return 0;")]
    [InlineData("System.Reflection.Assembly.Load(\"test\"); return 0;")]
    [InlineData("return service.Calculate(\"overload\");")]
    [InlineData("return service.Hidden;")]
    [InlineData("service.Hidden = 1; return 0;")]
    [InlineData("return ScriptFoundry.Tests.TestService.StaticValue;")]
    [InlineData("var instance = new ScriptFoundry.Tests.TestService(); return 0;")]
    [InlineData("dynamic item = service; return item.Calculate(1);")]
    [InlineData("lock(service) { return 0; }")]
    [InlineData("goto done; done: return 0;")]
    [InlineData("foreach (var item in new System.Collections.Generic.List<int>()) { } return 0;")]
    [InlineData("var callback = () => 1; return callback();")]
    [InlineData("return typeof(int).GetHashCode();")]
    [InlineData("return $\"{service}\".Length;")]
    [InlineData("#if false\nreturn 123;\n#endif\nreturn 0;")]
    [InlineData("return 0; } public static int Evil() { return 1;")]
    [InlineData("return service.Calculate(service.Hidden);")]
    [InlineData("return true ? service.Hidden : 0;")]
    [InlineData("var a = new int[1]; return a[0];")]
    [InlineData("unsafe { int* x = stackalloc int[1]; } return 0;")]
    public void RejectsUnauthorizedCodeRecursively(string source)
    {
        var (compiler, _, _, _) = CompilerTestHelpers.CreateCompilerContext();
        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<TestService, int>>(source, "service"));
    }

    [Theory]
    [InlineData("return missing;")]
    [InlineData("return \"wrong\";")]
    [InlineData("if (x > 1) return x;")]
    [InlineData("int y = ; return y;")]
    [InlineData("int x = 1; return x;")]
    public void ReportsSemanticAndSyntaxErrors(string source)
    {
        var exception = Assert.Throws<ScriptCompilationException>(() => new SafeCompiler().Compile<Func<int, int>>(source, "x"));
        Assert.True(exception.Diagnostics.HasErrors);
    }

    [Fact]
    public void SetterPermissionDoesNotGrantGetterAndCompoundAssignmentsRequireBoth()
    {
        var types = new TypeRegistry();
        types.Register(typeof(TestService));
        var properties = new PropertyRegistry();
        properties.Register(typeof(TestService).GetProperty("Value")!, allowRead: false, allowWrite: true);
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types,
            Properties = properties
        });
        using var allowed = compiler.Compile<Func<TestService, int>>("service.Value = 4; return 0;", "service");
        var service = new TestService();
        allowed.Function(service);
        Assert.Equal(4, service.Value);

        var forbiddenScripts = new[]
        {
            "return service.Value;",
            "service.Value += 1; return 0;",
            "service.Value++; return 0;"
        };

        foreach (var code in forbiddenScripts)
        {
            Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<TestService, int>>(code, "service"));
        }
    }

    [Fact]
    public void RegistriesKeepOverloadsAndGenericArgumentsSeparate()
    {
        var types = new TypeRegistry();
        Assert.False(types.IsAllowed(typeof(Task<TestService>)));
        types.Register(typeof(TestService));
        Assert.True(types.IsAllowed(typeof(Task<TestService>)));
        Assert.Throws<ArgumentException>(() => types.Register(typeof(Type)));
        types.Register(typeof(Func<int>));
        Assert.True(types.IsAllowed(typeof(Func<int>)));

        var methods = new MethodRegistry();
        methods.Register(typeof(TestService).GetMethod("Calculate", [typeof(int)])!);
        Assert.False(methods.IsAllowed(typeof(TestService).GetMethod("Calculate", [typeof(string)])!));
        Assert.Throws<ArgumentException>(() => methods.Register(typeof(object).GetMethod("GetType")!));
        Assert.Throws<ArgumentException>(() => types.Register(typeof(ValueBox<Type>)));
    }

    [Fact]
    public void ClosedGenericTypesAndPrimitivePropertiesRequireExactRegistration()
    {
        var types = new TypeRegistry();
        types.Register(typeof(ValueBox<int>));
        var properties = new PropertyRegistry();
        properties.Register(typeof(ValueBox<int>).GetProperty("Value")!, allowWrite: true);
        properties.Register(typeof(string).GetProperty(nameof(string.Length))!);
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types,
            Properties = properties
        });
        using var script = compiler.Compile<Func<ValueBox<int>, string, int>>("box.Value = name.Length; return box.Value;", "box", "name");
        Assert.Equal(4, script.Function(new(), "test"));
        Assert.False(types.IsAllowed(typeof(ValueBox<string>)));
    }

    [Fact]
    public void AstCanBeCompiledAndForgedNodesAreValidatedAgain()
    {
        var compiler = new SafeCompiler();
        var ast = compiler.Analyze<Func<int, int>>("return x + 1;", "x").Ast;
        using var script = compiler.Compile<Func<int, int>>(ast, "x");
        Assert.Equal(3, script.Function(2));

        var forged = new BlockNode(new StatementNode[]
        {
            new ReturnNode(new VariableReferenceNode("x; System.IO.File.Delete(\"test\")", typeof(int)))
        });
        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<int, int>>(forged, "x"));

        var undeclared = new BlockNode(new StatementNode[]
        {
            new ReturnNode(new VariableReferenceNode("missing", typeof(int)))
        });
        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<int, int>>(undeclared));
    }

    [Fact]
    public void CacheIsBoundedAndDisposalReleasesDelegate()
    {
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Options = new()
            {
                CacheCapacity = 1
            }
        });
        using var first = compiler.Compile<Func<int>>("return 1;");
        using var same = compiler.Compile<Func<int>>("return 1;");
        Assert.Equal(first.ScriptId, same.ScriptId);
        Assert.NotSame(first.Function.Method.Module.Assembly, same.Function.Method.Module.Assembly);

        using var second = compiler.Compile<Func<int>>("return 2;");
        Assert.Equal(1, compiler.CachedCompilationCount);
        first.Dispose();
        Assert.Throws<ObjectDisposedException>(() => first.Function);
        compiler.ClearCache();
        Assert.Equal(0, compiler.CachedCompilationCount);
    }

    [Fact]
    public void CachedImageNeverSkipsAuthorization()
    {
        var types = new TypeRegistry();
        types.Register(typeof(TestService));
        var registry = new RevocableRegistry();
        registry.Register(typeof(TestService).GetMethod("Calculate", [typeof(int)])!);
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types,
            Methods = registry
        });
        const string code = "return service.Calculate(2);";
        using var first = compiler.Compile<Func<TestService, int>>(code, "service");
        Assert.Equal(4, first.Function(new()));
        registry.Enabled = false;
        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<TestService, int>>(code, "service"));
    }

    [Fact]
    public async Task ConcurrentCompilationUsesIndependentCollectibleContexts()
    {
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Options = new()
            {
                CacheCapacity = 2
            }
        });
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Task.Run(() =>
        {
            using var script = compiler.Compile<Func<int, int>>("return arg0 * 2;");

            return script.Function(i);
        }, TestContext.Current.CancellationToken)));
        Assert.Equal(new[]
        {
            0,
            2,
            4,
            6
        }, results);
        Assert.Equal(1, compiler.CachedCompilationCount);
    }

    [Fact]
    public void DiagnosticsReferToTheOriginalScriptLines()
    {
        var exception = Assert.Throws<ScriptCompilationException>(() => new SafeCompiler().Compile<Func<int>>("int x = 1;\nreturn missing;"));
        Assert.Contains(exception.Diagnostics.Items, d => d.Id == "CS0103" && d.Line == 2 && d.Column == 8);

        using var script = new SafeCompiler().Compile<Func<int>>("int unused = 1;\nreturn 3;");
        Assert.Contains(script.Diagnostics.Items, d => d.Id == "CS0219" && d.Line == 1);
    }

    [Fact]
    public void AssemblyIsActuallyCollectible()
    {
        var reference = CompileAndRelease();

        for (var i = 0; i < TestConfiguration.UnloadCollectionAttempts && reference.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(reference.IsAlive);
    }

    [Fact]
    public void EnforcesResourceLimitsAndCancellation()
    {
        Assert.Throws<ScriptCompilationException>(() => new SafeCompiler(new SafeCompilerConfiguration
        {
            Options = new()
            {
                MaxSourceLength = 5
            }
        }).Compile<Func<int>>("return 1;"));
        Assert.Throws<ScriptCompilationException>(() => new SafeCompiler(new SafeCompilerConfiguration
        {
            Options = new()
            {
                MaxAstNodes = 3
            }
        }).Compile<Func<int>>("int x = 1; return x + 2;"));
        Assert.Throws<ScriptCompilationException>(() => new SafeCompiler(new SafeCompilerConfiguration
        {
            Options = new()
            {
                MaxAstDepth = 3
            }
        }).Compile<Func<int>>("return 1 + (2 + (3 + (4 + 5)));"));

        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => new SafeCompiler().Compile<Func<int>>("return 1;", cancel.Token));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CompileAndRelease()
    {
        using var script = new SafeCompiler().Compile<Func<int>>("return 4;");
        Assert.Equal(4, script.Function());

        return script.LoadContextReference;
    }

    private sealed class RevocableRegistry : IMethodRegistry
    {
        private readonly MethodRegistry _inner = new();

        public bool Enabled { get; set; } = true;

        public void Register(MethodInfo method)
        {
            _inner.Register(method);
        }

        public bool IsAllowed(MethodInfo method)
        {
            return Enabled && _inner.IsAllowed(method);
        }
    }
}
