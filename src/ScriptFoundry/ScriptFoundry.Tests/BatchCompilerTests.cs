using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Reflection;
using ScriptFoundry.Tests.Helpers;

namespace ScriptFoundry.Tests;

public sealed class BatchCompilerTests
{
    [Fact]
    public async Task DifferentSignaturesAndAsyncFunctionsShareOneAssemblyAndContext()
    {
        var (compiler, _, _, _) = CompilerTestHelpers.CreateCompilerContext();
        var scripts = new[]
        {
            ScriptDefinition.Create<Func<int, int>>("double", "return x * 2;", "x"),
            ScriptDefinition.Create<Func<string, string>>("greeting", "return name + \"!\";", "name"),
            ScriptDefinition.Create<Func<int, TestService, Task<int>>>("async", "return await service.CalculateAsync(x);", "x", "service"),
            ScriptDefinition.Create<Func<TestService, Task>>("notify", "await service.NotifyAsync(9); return;", "service")
        };

        using var batch = compiler.CompileBatch(scripts, TestContext.Current.CancellationToken);
        var twice = batch.GetFunction<Func<int, int>>("double");
        var greeting = batch.GetFunction<Func<string, string>>("greeting");
        var asynchronous = batch.GetFunction<Func<int, TestService, Task<int>>>("async");

        Assert.Equal(8, twice(4));
        Assert.Equal("test!", greeting("test"));
        Assert.Equal(12, await asynchronous(4, new TestService()));
        var service = new TestService();
        await batch.GetFunction<Func<TestService, Task>>("notify")(service);
        Assert.Equal(9, service.Value);
        Assert.Same(twice.Method.Module.Assembly, greeting.Method.Module.Assembly);
        Assert.Same(twice.Method.Module.Assembly, asynchronous.Method.Module.Assembly);
        Assert.True(twice.Method.Module.Assembly.IsCollectible);
        Assert.Equal("ScriptFoundry_" + batch.BatchId, twice.Method.Module.Assembly.GetName().Name);
        Assert.Same(AssemblyLoadContext.GetLoadContext(twice.Method.Module.Assembly),
            AssemblyLoadContext.GetLoadContext(asynchronous.Method.Module.Assembly));
        Assert.Equal(4, batch.Functions.Count);
        Assert.Equal(4, batch.Analyses.Count);
        Assert.Contains("BatchScript_0", batch.GeneratedSource);
    }

    [Theory]
    [InlineData("return System.Environment.TickCount;")]
    [InlineData("System.IO.File.Delete(\"no\"); return 0;")]
    [InlineData("return ScriptFoundryGenerated.BatchScript_0.Execute();")]
    [InlineData("return 0; } public static int Injected() { return 1;")]
    public void OneUnauthorizedScriptRejectsTheWholeBatch(string source)
    {
        var compiler = new SafeCompiler();
        var scripts = new[]
        {
            ScriptDefinition.Create<Func<int>>("safe", "return 1;"),
            ScriptDefinition.Create<Func<int>>("rejected", source)
        };

        var exception = Assert.Throws<ScriptCompilationException>(() => compiler.CompileBatch(scripts, TestContext.Current.CancellationToken));

        Assert.Contains("[rejected]", exception.Message);
        Assert.Equal(0, compiler.CachedCompilationCount);
    }

    [Fact]
    public void DiagnosticsIdentifyTheScriptAndOriginalLine()
    {
        var scripts = new[]
        {
            ScriptDefinition.Create<Func<int>>("valid", "return 1;"),
            ScriptDefinition.Create<Func<int>>("invalid", "int value = 1;\nreturn missing;")
        };
        var exception = Assert.Throws<ScriptCompilationException>(() => new SafeCompiler().CompileBatch(scripts, TestContext.Current.CancellationToken));

        Assert.Contains(exception.Diagnostics.Items, item => item.Id == "CS0103" && item.Line == 2 && item.Message.Contains("[invalid]"));
    }

    [Fact]
    public void RejectsEmptyBatchesDuplicateNamesAndInvalidLookups()
    {
        var compiler = new SafeCompiler();
        Assert.Throws<ArgumentException>(() => compiler.CompileBatch([], TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => ScriptDefinition.Create<Func<int>>(" ", "return 1;"));

        var definition = ScriptDefinition.Create<Func<int>>("value", "return 1;");
        var duplicateDefinitions = new[]
        {
            definition,
            definition
        };
        Assert.Throws<ArgumentException>(() => compiler.CompileBatch(duplicateDefinitions, TestContext.Current.CancellationToken));

        using var batch = compiler.CompileBatch(new[]
        {
            definition
        }, TestContext.Current.CancellationToken);
        Assert.Throws<KeyNotFoundException>(() => batch.GetFunction<Func<int>>("missing"));
        Assert.Throws<ArgumentException>(() => batch.GetFunction<Func<string>>("value"));
        Assert.Equal(1, batch.GetFunction<Func<int>>("value")());
    }

    [Fact]
    public void BatchCacheUsesOneImageAndIncludesDelegateTypesAndNames()
    {
        var compiler = new SafeCompiler();
        var definitions = new[]
        {
            ScriptDefinition.Create<Func<int>>("value", "return 1;")
        };
        using var first = compiler.CompileBatch(definitions, TestContext.Current.CancellationToken);
        using var second = compiler.CompileBatch(definitions, TestContext.Current.CancellationToken);

        Assert.Equal(first.BatchId, second.BatchId);
        Assert.Equal(1, compiler.CachedCompilationCount);
        Assert.NotSame(first.GetFunction<Func<int>>("value").Method.Module.Assembly,
            second.GetFunction<Func<int>>("value").Method.Module.Assembly);

        using var renamed = compiler.CompileBatch(new[]
        {
            ScriptDefinition.Create<Func<int>>("renamed", "return 1;")
        }, TestContext.Current.CancellationToken);
        Assert.NotEqual(first.BatchId, renamed.BatchId);
        Assert.Equal(2, compiler.CachedCompilationCount);
    }

    [Fact]
    public void BatchDisposalReleasesOwnedDelegatesAndIsIdempotent()
    {
        var batch = new SafeCompiler().CompileBatch(new[]
        {
            ScriptDefinition.Create<Func<int>>("value", "return 1;")
        }, TestContext.Current.CancellationToken);
        var function = batch.GetFunction<Func<int>>("value");
        batch.Dispose();
        batch.Dispose();

        Assert.Throws<ObjectDisposedException>(() => batch.GetFunction<Func<int>>("value"));
        Assert.Throws<ObjectDisposedException>(() => batch.Functions);
        Assert.Equal(1, function());
    }

    [Fact]
    public void BatchAssemblyIsActuallyUnloadedAfterAllFunctionsAreReleased()
    {
        var reference = CompileAndReleaseBatch();
        for (var attempt = 0; attempt < Configuration.TestConfiguration.UnloadCollectionAttempts && reference.IsAlive; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.False(reference.IsAlive);
    }

    [Fact]
    public void EnforcesBatchLimitsAndCancellation()
    {
        var definitions = new[]
        {
            ScriptDefinition.Create<Func<int>>("first", "return 1;"),
            ScriptDefinition.Create<Func<int>>("second", "return 2;")
        };
        var countLimited = new SafeCompiler(new SafeCompilerConfiguration
        {
            Options = new SafeCompilerOptions
            {
                MaxBatchScripts = 1
            }
        });
        var sizeLimited = new SafeCompiler(new SafeCompilerConfiguration
        {
            Options = new SafeCompilerOptions
            {
                MaxBatchSourceLength = 10
            }
        });

        Assert.Throws<ScriptCompilationException>(() => countLimited.CompileBatch(definitions, TestContext.Current.CancellationToken));
        Assert.Throws<ScriptCompilationException>(() => sizeLimited.CompileBatch(definitions, TestContext.Current.CancellationToken));

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => new SafeCompiler().CompileBatch(definitions, cancellation.Token));
    }

    [Fact]
    public void ManyFunctionsCompileIntoExactlyOneAssembly()
    {
        var definitions = Enumerable.Range(0, Configuration.TestConfiguration.BatchScaleScriptCount)
            .Select(index => ScriptDefinition.Create<Func<int, int>>($"script-{index}", $"return arg0 + {index};"))
            .ToArray();

        using var batch = new SafeCompiler().CompileBatch(definitions, TestContext.Current.CancellationToken);
        var functions = batch.Functions.Values.ToArray();
        var assemblies = functions.Select(function => function.Method.Module.Assembly).Distinct().ToArray();

        Assert.Single(assemblies);
        Assert.Equal(definitions.Length, functions.Length);
        var lastIndex = definitions.Length - 1;
        Assert.Equal(lastIndex + 2, batch.GetFunction<Func<int, int>>($"script-{lastIndex}")(2));
    }

    [Fact]
    public void DefinitionSnapshotsParameterNamesAndKeepsScriptsIndependent()
    {
        var names = new[]
        {
            "x"
        };
        var first = ScriptDefinition.Create<Func<int, int>>("first", "int value = x; return value;", names);
        names[0] = "changed";
        var definitions = new[]
        {
            first,
            ScriptDefinition.Create<Func<int, int>>("second", "int value = x + 2; return value;", "x")
        };

        using var batch = new SafeCompiler().CompileBatch(definitions, TestContext.Current.CancellationToken);

        Assert.Equal(3, batch.GetFunction<Func<int, int>>("first")(3));
        Assert.Equal(5, batch.GetFunction<Func<int, int>>("second")(3));
    }

    [Fact]
    public void CachedBatchImagesNeverBypassAuthorization()
    {
        var (_, types, _, _) = CompilerTestHelpers.CreateCompilerContext();
        var methods = new RevocableMethodRegistry();
        methods.Register(typeof(TestService).GetMethod(nameof(TestService.Calculate), [typeof(int)])!);
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types,
            Methods = methods
        });
        var scripts = new[]
        {
            ScriptDefinition.Create<Func<TestService, int>>("calculate", "return service.Calculate(2);", "service")
        };

        using var first = compiler.CompileBatch(scripts, TestContext.Current.CancellationToken);
        Assert.Equal(4, first.GetFunction<Func<TestService, int>>("calculate")(new TestService()));
        methods.Enabled = false;

        var exception = Assert.Throws<ScriptCompilationException>(() => compiler.CompileBatch(scripts, TestContext.Current.CancellationToken));
        Assert.Contains("[calculate]", exception.Message);
        Assert.Equal(1, compiler.CachedCompilationCount);
    }

    [Fact]
    public void AstComplexityIsRejectedBeforeTheBatchCanBeCachedOrLoaded()
    {
        var configuration = new SafeCompilerConfigurationBuilder()
            .WithOptions(options => options with
            {
                MaxAstNodes = 6
            })
            .Build();

        var compiler = new SafeCompiler(configuration);
        var scripts = new[]
        {
            ScriptDefinition.Create<Func<int>>("simple", "return 1;"),
            ScriptDefinition.Create<Func<int, int>>("complex", "int value = x + 1; return value;", "x")
        };

        var exception = Assert.Throws<ScriptCompilationException>(() => compiler.CompileBatch(scripts, TestContext.Current.CancellationToken));

        Assert.Contains("[complex]", exception.Message);
        Assert.Contains("AST complexity limit exceeded", exception.Message);
        Assert.Equal(0, compiler.CachedCompilationCount);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CompileAndReleaseBatch()
    {
        var definitions = new[]
        {
            ScriptDefinition.Create<Func<int>>("first", "return 1;"),
            ScriptDefinition.Create<Func<int>>("second", "return 2;")
        };
        using var batch = new SafeCompiler().CompileBatch(definitions, TestContext.Current.CancellationToken);
        Assert.Equal(1, batch.GetFunction<Func<int>>("first")());

        return batch.LoadContextReference;
    }

    private sealed class RevocableMethodRegistry : IMethodRegistry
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
