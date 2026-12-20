namespace ScriptFoundry.Tests;

public sealed class AdvancedCompilerTests
{
    [Fact]
    public async Task ValueTaskScriptsSupportResultsAndAwaitedHostCalls()
    {
        var compiler = CreateCompiler();
        using var script = compiler.Compile<Func<AdvancedHost, ValueTask<int>>>("await host.Complete(); return await host.Read<int>(42);", "host");
        Assert.Equal(42, await script.Function(new AdvancedHost()));
        using var empty = compiler.Compile<Func<AdvancedHost, ValueTask>>("await host.Complete(); return;", "host");
        await empty.Function(new AdvancedHost());
    }

    [Fact]
    public void AuthorizedGenericMethodsAreCheckedAgainWhenCompilingTheAst()
    {
        var compiler = CreateCompiler();
        var analysis = compiler.Analyze<Func<AdvancedHost, int>>("return context.ReadVariable<int>(\"player.value\");", "context");
        using var script = compiler.Compile<Func<AdvancedHost, int>>(analysis.Ast, "context");
        Assert.Equal(42, script.Function(new AdvancedHost()));
        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<AdvancedHost, object>>("return context.ReadVariable<System.Type>(\"player.value\");", "context"));
    }

    [Fact]
    public void IndexersConstantsAndInlineCallbacksUseTheExistingPipeline()
    {
        var compiler = CreateCompiler();
        using var script = compiler.Compile<Func<AdvancedHost, int>>("return context.Apply(x => x + context[1]);", "context");
        Assert.Equal(44, script.Function(new AdvancedHost()));
        using var constant = compiler.Compile<Func<double>>("return Math.PI;");
        Assert.Equal(Math.PI, constant.Function());
    }

    [Fact]
    public async Task AliasesAndValueTaskWorkInBatches()
    {
        var scripts = new[]
        {
            ScriptDefinition.Create<Func<AdvancedHost, ValueTask<int>>>("read", "return await host.Read<int>(42);", "host"),
            ScriptDefinition.Create<Func<int>>("alias", "return Alias.Answer();")
        };

        using var batch = CreateCompiler().CompileBatch(scripts, TestContext.Current.CancellationToken);
        Assert.Equal(42, await batch.GetFunction<Func<AdvancedHost, ValueTask<int>>>("read")(new AdvancedHost()));
        Assert.Equal(42, batch.GetFunction<Func<int>>("alias")());
    }

    [Fact]
    public void GeneratedContextPropertiesCompileIntoRealFuncsAndStageWrites()
    {
        using var schema = ScriptContextSchema.Create(new ScriptContextSchemaConfiguration
        {
            ContextBaseType = typeof(SchemaTestContext),
            Variables = new[]
            {
                new ScriptVariableDefinition("player.stats.score", typeof(double)),
                new ScriptVariableDefinition("player.target", typeof(double), true)
            }
        });

        var types = new TypeRegistry();
        types.Register(typeof(SchemaTestContext), TypeAccess.PublicMembers);
        foreach (var type in schema.Types)
        {
            types.Register(type, TypeAccess.PublicMembers);
        }

        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });

        var signature = typeof(Func<,,>).MakeGenericType(schema.ContextType, typeof(bool), typeof(double));
        var definition = ScriptDefinition.Create("read", "var value = context.Variables.player.stats.score; context.Variables.player.target = value * 2; return previous ? value : 0;", signature, "context", "previous");
        using var batch = compiler.CompileBatch([definition], TestContext.Current.CancellationToken);
        var values = new SchemaTestContext(21);
        var context = schema.CreateContext(values);
        Assert.Equal(21.0, batch.Functions["read"].DynamicInvoke(context, true));
        Assert.Equal(42.0, values.Written);
        Assert.Throws<ScriptCompilationException>(() => compiler.CompileBatch([ScriptDefinition.Create("invalid", "context.Variables.player.stats.score = 1; return 0;", signature, "context", "previous")]));
    }

    [Fact]
    public void HostNodesForwardTheMembersOfTheObjectTheContextResolvesForTheirPath()
    {
        using var schema = ScriptContextSchema.Create(new ScriptContextSchemaConfiguration
        {
            ContextBaseType = typeof(SchemaTestContext),
            Variables = [new ScriptVariableDefinition("orders.*.status", typeof(double))],
            HostNodes = [new ScriptHostNodeDefinition("orders", typeof(SchemaTestCollection)), new ScriptHostNodeDefinition("orders.*", typeof(SchemaTestInstance))]
        });

        var types = new TypeRegistry();
        types.Register(typeof(SchemaTestContext), TypeAccess.PublicMembers);
        types.Register(typeof(SchemaTestCollection), TypeAccess.PublicMembers);
        types.Register(typeof(SchemaTestInstance), TypeAccess.PublicMembers);
        foreach (var type in schema.Types)
        {
            types.Register(type, TypeAccess.PublicMembers);
        }

        var compiler = new SafeCompiler(new SafeCompilerConfiguration { Types = types });
        var signature = typeof(Func<,,>).MakeGenericType(schema.ContextType, typeof(bool), typeof(string));
        var source = "context.Variables.orders.Create(\"a\"); return context.Variables.orders.Has(\"a\") ? (context.Variables.orders.Count == 1 ? context.Variables.orders[\"a\"].Id : \"count\") : \"missing\";";
        using var batch = compiler.CompileBatch([ScriptDefinition.Create("host", source, signature, "context", "previous")], TestContext.Current.CancellationToken);
        var values = new SchemaTestContext(1);
        Assert.Equal("orders.a", batch.Functions["host"].DynamicInvoke(schema.CreateContext(values), true));
        Assert.Equal(["orders", "orders", "orders", "orders.a"], values.HostNodePaths);
    }

    [Fact]
    public void SchemasCompiledTogetherStayUsableUntilEachOneIsDisposed()
    {
        var schemas = ScriptContextSchema.CreateMany(
        [
            new ScriptContextSchemaConfiguration { ContextBaseType = typeof(SchemaTestContext), Variables = [new ScriptVariableDefinition("first", typeof(double)) { Slot = 0 }] },
            new ScriptContextSchemaConfiguration { ContextBaseType = typeof(SchemaTestContext), Variables = [new ScriptVariableDefinition("second", typeof(double)) { Slot = 0 }] }
        ]);

        Assert.Same(schemas[0].Assembly, schemas[1].Assembly);
        Assert.NotEqual(schemas[0].ContextType, schemas[1].ContextType);
        Assert.DoesNotContain(schemas[1].ContextType, schemas[0].Types);
        schemas[0].Dispose();
        Assert.NotNull(schemas[1].CreateContext(new SchemaTestContext(1)));
        schemas[1].Dispose();
    }

    [Fact]
    public void NegativeConstantsKeepTheirParenthesesWhenTheyAreCast()
    {
        var compiler = new SafeCompiler(new SafeCompilerConfigurationBuilder().AllowType<object>().Build());
        using var script = compiler.Compile<Func<object>>("return (object)(-99.0);");
        Assert.Equal(-99.0, script.Function());
    }

    [Fact]
    public async Task ASingleExpressionIsTheBodyLikeAnExpressionBodiedMember()
    {
        var compiler = new SafeCompiler(new SafeCompilerConfigurationBuilder().AllowType<AdvancedHost>(TypeAccess.PublicMembers).Build());
        using var value = compiler.Compile<Func<int, int>>("x * 2", "x");
        using var asynchronous = compiler.Compile<Func<AdvancedHost, ValueTask<int>>>("await host.Read(21) * 2", "host");
        using var statements = compiler.Compile<Func<int, int>>("var doubled = x * 2;\nreturn doubled + 1;", "x");

        Assert.Equal(8, value.Function(4));
        Assert.Equal(42, await asynchronous.Function(new AdvancedHost()));
        Assert.Equal(9, statements.Function(4));
        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<int, int>>("x * 2;", "x"));
    }

    [Fact]
    public void GeneratedPropertiesNameTheVariableTheyAccessAndShortcutsReachRootNodes()
    {
        using var schema = ScriptContextSchema.Create(new ScriptContextSchemaConfiguration
        {
            ContextBaseType = typeof(SchemaTestContext),
            Variables = [new ScriptVariableDefinition("player.stats.score", typeof(double)) { Slot = 0 }],
            RootMembersAreContextMembers = true
        });

        var player = schema.ContextType.GetProperty("player")!;
        var stats = player.PropertyType.GetProperty("stats")!;
        var score = stats.PropertyType.GetProperty("score")!;
        Assert.Equal("player.stats.score", schema.VariableAccessedBy(score)?.Path);
        Assert.Null(schema.VariableAccessedBy(stats));
    }

    [Fact]
    public void ScriptsReadRootVariablesAndCallTypedFunctionsWithoutTheContextPrefix()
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

        var compiler = new SafeCompiler(new SafeCompilerConfiguration { Types = types });
        var signature = typeof(Func<,,>).MakeGenericType(schema.ContextType, typeof(bool), typeof(double));
        var definition = ScriptDefinition.Create("read", "player.target = Functions.scale(score); return previous ? score : 0;", signature, "context", "previous").WithFirstParameterMembersInScope();
        using var batch = compiler.CompileBatch([definition], TestContext.Current.CancellationToken);
        var values = new SchemaTestContext(21);

        Assert.Equal(21.0, batch.Functions["read"].DynamicInvoke(schema.CreateContext(values), true));
        Assert.Equal(210.0, values.Written);
        var hostInvoker = schema.CreateHostInvoker<Func<SchemaTestContext, bool, object>>(batch.Functions["read"]);
        Assert.Equal(21.0, hostInvoker(values, true));
        var nodes = ScriptAst.NodesInSourceOrder(batch.Analyses["read"].Ast);
        Assert.IsType<BlockNode>(nodes[0]);
        Assert.True(nodes.ToList().FindIndex(node => node is AssignmentNode) < nodes.ToList().FindIndex(node => node is ReturnNode));
        Assert.Equal("score", schema.VariableAccessedBy(schema.ContextType.GetProperty("score")!)?.Path);
        Assert.Equal("scale", schema.FunctionNameCalledBy(schema.Types.Single(type => type.Name == "ContextFunctions").GetMethod("scale")!));
        Assert.ThrowsAny<ScriptFoundryException>(() => compiler.CompileBatch([ScriptDefinition.Create("prefixed", "return context.Variables.score;", signature, "context", "previous").WithFirstParameterMembersInScope()]));
    }

    [Fact]
    public void AnExportedPackageRunsAfterTheOriginalCompilationIsReleased()
    {
        byte[] package;
        using (var schema = ScriptContextSchema.Create(new ScriptContextSchemaConfiguration
        {
            ContextBaseType = typeof(SchemaTestContext),
            Variables = [new ScriptVariableDefinition("score", typeof(double)) { Slot = 0 }],
            RootMembersAreContextMembers = true
        }))
        {
            var types = new TypeRegistry();
            types.Register(typeof(SchemaTestContext), TypeAccess.PublicMembers);
            foreach (var type in schema.Types)
            {
                types.Register(type, TypeAccess.PublicMembers);
            }

            var signature = typeof(Func<,,>).MakeGenericType(schema.ContextType, typeof(bool), typeof(double));
            using var batch = new SafeCompiler(new SafeCompilerConfiguration { Types = types })
                .CompileBatch([ScriptDefinition.Create("read", "previous ? score * 2 : 0", signature, "context", "previous").WithFirstParameterMembersInScope()], TestContext.Current.CancellationToken);
            package = ScriptPackage.Export([schema], batch);
        }

        using var loaded = ScriptPackage.Load(package, [typeof(SchemaTestContext).Assembly]);
        var invoke = loaded.CreateHostInvoker<Func<SchemaTestContext, bool, double>>("read");

        Assert.Equal(["read"], loaded.ScriptNames);
        Assert.Equal(42.0, invoke(new SchemaTestContext(21), true));
        Assert.Throws<InvalidDataException>(() => ScriptPackage.Load([1, 2, 3, 4, 5, 6, 7, 8], []));
    }

    [Fact]
    public void APackageCompiledAgainstAHostMemberThatNoLongerExistsIsRejectedWhenLoaded()
    {
        using var schema = ScriptContextSchema.Create(new ScriptContextSchemaConfiguration
        {
            ContextBaseType = typeof(SchemaTestContext),
            Variables = [new ScriptVariableDefinition("score", typeof(double)) { Slot = 0 }],
            RootMembersAreContextMembers = true
        });
        var types = new TypeRegistry();
        types.Register(typeof(SchemaTestContext), TypeAccess.PublicMembers);
        foreach (var type in schema.Types)
        {
            types.Register(type, TypeAccess.PublicMembers);
        }

        var signature = typeof(Func<,,>).MakeGenericType(schema.ContextType, typeof(bool), typeof(double));
        using var batch = new SafeCompiler(new SafeCompilerConfiguration { Types = types })
            .CompileBatch([ScriptDefinition.Create("read", "previous ? score * 2 : 0", signature, "context", "previous").WithFirstParameterMembersInScope()], TestContext.Current.CancellationToken);
        var package = ScriptPackage.Export([schema], batch);
        var packageNeedingARenamedHostMember = ReplaceEveryOccurrence(package, "ReadVariable"u8, "ReadVariablX"u8);

        var rejection = Assert.Throws<InvalidDataException>(() => ScriptPackage.Load(packageNeedingARenamedHostMember, [typeof(SchemaTestContext).Assembly]));

        Assert.NotEqual(package, packageNeedingARenamedHostMember);
        Assert.IsAssignableFrom<MissingMemberException>(rejection.InnerException);
    }

    private static byte[] ReplaceEveryOccurrence(byte[] content, ReadOnlySpan<byte> searched, ReadOnlySpan<byte> replacement)
    {
        var replaced = content.ToArray();
        var remaining = replaced.AsSpan();
        for (var found = remaining.IndexOf(searched); found >= 0; found = remaining.IndexOf(searched))
        {
            replacement.CopyTo(remaining[found..]);
            remaining = remaining[(found + searched.Length)..];
        }

        return replaced;
    }

    [Fact]
    public void DiscardingTheCompilationDataOfOneSchemaKeepsTheSchemasCompiledWithItUsable()
    {
        ScriptContextSchemaConfiguration Configuration(string variable) => new()
        {
            ContextBaseType = typeof(SchemaTestContext),
            Variables = [new ScriptVariableDefinition(variable, typeof(double)) { Slot = 0 }],
            RootMembersAreContextMembers = true
        };
        var schemas = ScriptContextSchema.CreateMany([Configuration("score"), Configuration("level")]);
        try
        {
            schemas[0].DiscardCompilationData();
            schemas[0].DiscardCompilationData();
            var types = new TypeRegistry();
            types.Register(typeof(SchemaTestContext), TypeAccess.PublicMembers);
            foreach (var type in schemas[1].Types)
            {
                types.Register(type, TypeAccess.PublicMembers);
            }

            var signature = typeof(Func<,,>).MakeGenericType(schemas[1].ContextType, typeof(bool), typeof(double));
            using var batch = new SafeCompiler(new SafeCompilerConfiguration { Types = types })
                .CompileBatch([ScriptDefinition.Create("read", "level * 2", signature, "context", "previous").WithFirstParameterMembersInScope()], TestContext.Current.CancellationToken);

            Assert.Equal(42.0, schemas[1].CreateHostInvoker<Func<SchemaTestContext, bool, double>>(batch.Functions["read"])(new SchemaTestContext(21), true));
        }
        finally
        {
            foreach (var schema in schemas)
            {
                schema.Dispose();
            }
        }
    }

    [Fact]
    public void DiscardingCompilationDataKeepsCompiledFunctionsRunning()
    {
        using var schema = ScriptContextSchema.Create(new ScriptContextSchemaConfiguration
        {
            ContextBaseType = typeof(SchemaTestContext),
            Variables = [new ScriptVariableDefinition("score", typeof(double)) { Slot = 0 }],
            RootMembersAreContextMembers = true
        });
        var types = new TypeRegistry();
        types.Register(typeof(SchemaTestContext), TypeAccess.PublicMembers);
        foreach (var type in schema.Types)
        {
            types.Register(type, TypeAccess.PublicMembers);
        }

        var signature = typeof(Func<,,>).MakeGenericType(schema.ContextType, typeof(bool), typeof(double));
        using var batch = new SafeCompiler(new SafeCompilerConfiguration { Types = types })
            .CompileBatch([ScriptDefinition.Create("read", "score * 2", signature, "context", "previous").WithFirstParameterMembersInScope()], TestContext.Current.CancellationToken);
        var invoke = schema.CreateHostInvoker<Func<SchemaTestContext, bool, double>>(batch.Functions["read"]);

        Assert.Same(System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(schema.Assembly), batch.LoadContextReference.Target);
        batch.DiscardCompilationData();
        schema.DiscardCompilationData();

        Assert.Equal(42.0, invoke(new SchemaTestContext(21), true));
        Assert.Throws<InvalidOperationException>(() => batch.Analyses);
        Assert.Throws<InvalidOperationException>(() => schema.Types);
    }

    private static SafeCompiler CreateCompiler()
    {
        var configuration = new SafeCompilerConfigurationBuilder()
            .AllowType<AdvancedHost>(TypeAccess.PublicMembers)
            .AllowType<Func<int, int>>()
            .AllowType(typeof(Math), TypeAccess.PublicMembers)
            .WithTypeAlias("Alias", typeof(AdvancedHost))
            .Build();

        return new SafeCompiler(configuration);
    }
}

public sealed class AdvancedHost
{
    public int this[int index] => 40 + index;

    public T ReadVariable<T>(string path)
    {
        return (T)(object)42;
    }

    public ValueTask<T> Read<T>(T value)
    {
        return ValueTask.FromResult(value);
    }

    public ValueTask Complete()
    {
        return ValueTask.CompletedTask;
    }

    public int Apply(Func<int, int> callback)
    {
        return callback(3);
    }

    public static int Answer()
    {
        return 42;
    }
}

public class SchemaTestContext
{
    private readonly SchemaTestContext _values;
    private readonly double _value;
    private readonly List<string> _hostNodePaths = [];

    public SchemaTestContext(double value)
    {
        _value = value;
        _values = this;
    }

    public SchemaTestContext(SchemaTestContext source)
    {
        _values = source;
    }

    public double Written { get; private set; }

    public T ReadVariable<T>(int index)
    {
        return (T)(object)_values._value;
    }

    public T ReadVariable<T>(string path)
    {
        return (T)(object)_values._value;
    }

    public void WriteVariable<T>(int index, T value)
    {
        _values.Written = (double)(object)value!;
    }

    public List<string> HostNodePaths => _values._hostNodePaths;

    public T ReadHostNode<T>(string path)
    {
        _values._hostNodePaths.Add(path);
        return (T)(typeof(T) == typeof(SchemaTestCollection) ? new SchemaTestCollection(path) : (object)new SchemaTestInstance(path));
    }

    public void WriteVariable<T>(string path, T value)
    {
        _values.Written = (double)(object)value!;
    }

    public T CallFunction<T>(string name, object[] arguments)
    {
        return (T)(object)((double)arguments[0] * 10);
    }
}

public sealed class SchemaTestCollection(string path)
{
    public int Count => 1;

    public bool Has(string id) => path == "orders" && id == "a";

    public void Create(string id)
    {
    }
}

public sealed class SchemaTestInstance(string path)
{
    public string Id => path;
}
