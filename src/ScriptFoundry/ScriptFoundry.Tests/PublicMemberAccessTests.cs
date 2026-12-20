namespace ScriptFoundry.Tests;

public sealed class PublicMemberAccessTests
{
    [Fact]
    public async Task PublicTaskMembersSupportDelayPropertiesAndCancellation()
    {
        var types = new TypeRegistry();
        types.Register(typeof(Task), TypeAccess.PublicMembers);
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });

        using var delay = compiler.Compile<Func<Task>>("await Task.Delay(1); return;");
        await delay.Function();

        using var completed = compiler.Compile<Func<bool>>("return Task.CompletedTask.IsCompleted;");
        Assert.True(completed.Function());

        using var cancellable = compiler.Compile<Func<CancellationToken, Task>>("await Task.Delay(1, token); return;", "token");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancellable.Function(cancellation.Token));
    }

    [Fact]
    public void TypeOnlyRemainsTheDefaultAndIndividualRegistrationsStillWork()
    {
        var types = new TypeRegistry();
        types.Register(typeof(PublicMemberService));
        var methods = new MethodRegistry();
        methods.Register(typeof(PublicMemberService).GetMethod(nameof(PublicMemberService.Calculate), [typeof(int)])!);
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types,
            Methods = methods
        });

        using var allowed = compiler.Compile<Func<PublicMemberService, int>>("return service.Calculate(2);", "service");
        Assert.Equal(4, allowed.Function(new PublicMemberService()));
        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<PublicMemberService, int>>("return service.Calculate(\"abc\");", "service"));
        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<PublicMemberService, int>>("return service.Value;", "service"));
    }

    [Fact]
    public void PublicMembersAllowOverloadsAccessorsAndInheritedMembers()
    {
        var types = new TypeRegistry();
        types.Register(typeof(PublicMemberService), TypeAccess.PublicMembers);
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });
        using var script = compiler.Compile<Func<PublicMemberService, int>>("""
            service.Value = service.Calculate(2);
            service.Value += service.Calculate("abc");
            service.Value++;
            service.InheritedValue = service.CalculateInherited(1);
            return service.ReadOnly + service.InheritedValue + service.PrivateSetter + ScriptFoundry.Tests.PublicMemberService.InheritedStaticValue;
            """, "service");

        Assert.Equal(32, script.Function(new PublicMemberService()));
    }

    [Fact]
    public void PublicMembersAreScopedToTheExposedReceiverType()
    {
        var types = new TypeRegistry();
        types.Register(typeof(Task), TypeAccess.PublicMembers);
        types.Register(typeof(object));
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });

        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<object, int>>("return value.GetHashCode();", "value"));
        using var allowed = compiler.Compile<Func<Task, int>>("return task.GetHashCode();", "task");
        var task = Task.CompletedTask;
        Assert.Equal(task.GetHashCode(), allowed.Function(task));
    }

    [Fact]
    public void PublicMembersDoNotAutomaticallyExposeReturnedTypesOrTheirMembers()
    {
        var types = new TypeRegistry();
        types.Register(typeof(PublicMemberService), TypeAccess.PublicMembers);
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });
        const string source = "return service.Child.Value;";

        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<PublicMemberService, int>>(source, "service"));
        types.Register(typeof(PublicMemberChild));
        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<PublicMemberService, int>>(source, "service"));
        types.Register(typeof(PublicMemberChild), TypeAccess.PublicMembers);

        using var allowed = compiler.Compile<Func<PublicMemberService, int>>(source, "service");
        Assert.Equal(23, allowed.Function(new PublicMemberService()));
    }

    [Theory]
    [InlineData("return service.GetType().GetHashCode();")]
    [InlineData("return service.Many(1, 2);")]
    [InlineData("service.PrivateSetter = 1; return 0;")]
    [InlineData("service.InitOnly = 1; return 0;")]
    [InlineData("return service.Field;")]
    public void PublicMembersPreserveStructuralRestrictions(string source)
    {
        var types = new TypeRegistry();
        types.Register(typeof(PublicMemberService), TypeAccess.PublicMembers);
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });

        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<PublicMemberService, int>>(source, "service"));
    }

    [Fact]
    public void ForbiddenTypesAndUnknownAccessModesAreRejected()
    {
        var types = new TypeRegistry();

        Assert.Throws<ArgumentException>(() => types.Register(typeof(Type), TypeAccess.PublicMembers));
        Assert.Throws<ArgumentException>(() => types.Register(typeof(System.Reflection.Assembly), TypeAccess.PublicMembers));
        Assert.Throws<ArgumentException>(() => types.Register(typeof(Func<int>), TypeAccess.PublicMembers));
        Assert.Throws<ArgumentOutOfRangeException>(() => types.Register(typeof(Task), (TypeAccess)42));
    }

    [Fact]
    public async Task BatchAndManuallySuppliedAstUseTheSamePolicy()
    {
        var types = new TypeRegistry();
        ITypeRegistry registry = types;
        registry.Register(typeof(Task), TypeAccess.PublicMembers);
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = registry
        });
        var scripts = new[]
        {
            ScriptDefinition.Create<Func<Task>>("delay", "await Task.Delay(1); return;"),
            ScriptDefinition.Create<Func<bool>>("completed", "return Task.CompletedTask.IsCompleted;")
        };

        using var batch = compiler.CompileBatch(scripts, TestContext.Current.CancellationToken);
        await batch.GetFunction<Func<Task>>("delay")();
        Assert.True(batch.GetFunction<Func<bool>>("completed")());

        var ast = compiler.Analyze<Func<Task>>("await Task.Delay(1); return;").Ast;
        using var compiledAst = compiler.Compile<Func<Task>>(ast);
        await compiledAst.Function();
    }

    [Fact]
    public void UpgradingTypeAccessDoesNotDowngradeOnSubsequentTypeOnlyRegistration()
    {
        var types = new TypeRegistry();
        types.Register(typeof(PublicMemberService));
        types.Register(typeof(PublicMemberService), TypeAccess.PublicMembers);
        types.Register(typeof(PublicMemberService));

        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });
        using var script = compiler.Compile<Func<PublicMemberService, int>>("return service.Calculate(2);", "service");

        Assert.Equal(4, script.Function(new PublicMemberService()));
    }

    [Fact]
    public void PublicMembersIncludeInheritedInterfaceContracts()
    {
        var types = new TypeRegistry();
        types.Register(typeof(IPublicMemberService), TypeAccess.PublicMembers);
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });

        using var script = compiler.Compile<Func<IPublicMemberService, int>>("return service.Calculate(3);", "service");
        Assert.Equal(6, script.Function(new PublicMemberService()));
    }

    [Fact]
    public void ClosedGenericTypesNeedTheirOwnPublicMemberRegistration()
    {
        var types = new TypeRegistry();
        types.Register(typeof(Task), TypeAccess.PublicMembers);
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });

        using var inherited = compiler.Compile<Func<Task<int>, bool>>("return task.IsCompleted;", "task");
        Assert.True(inherited.Function(Task.FromResult(3)));
        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<Task<int>, int>>("return task.Result;", "task"));

        types.Register(typeof(Task<int>), TypeAccess.PublicMembers);
        using var result = compiler.Compile<Func<Task<int>, int>>("return task.Result;", "task");
        Assert.Equal(3, result.Function(Task.FromResult(3)));
    }

    [Fact]
    public void CustomRegistriesKeepTypeOnlySemanticsUnlessTheySupportPublicMembers()
    {
        ITypeRegistry types = new BasicTypeRegistry();
        types.Register(typeof(Task), TypeAccess.TypeOnly);

        Assert.True(types.IsAllowed(typeof(Task)));
        Assert.Throws<NotSupportedException>(() => types.Register(typeof(Task), TypeAccess.PublicMembers));
    }

    private sealed class BasicTypeRegistry : ITypeRegistry
    {
        private readonly TypeRegistry _inner = new();

        public void Register(Type type)
        {
            _inner.Register(type);
        }

        public bool IsAllowed(Type type)
        {
            return _inner.IsAllowed(type);
        }
    }
}
