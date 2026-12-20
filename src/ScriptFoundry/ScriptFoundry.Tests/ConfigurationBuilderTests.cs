namespace ScriptFoundry.Tests;

public sealed class ConfigurationBuilderTests
{
    [Fact]
    public async Task FluentPublicTypeRegistrationWorksWithBatchCompilation()
    {
        var configuration = new SafeCompilerConfigurationBuilder()
            .AllowType<Task>(TypeAccess.PublicMembers)
            .WithOptions(options => options with
            {
                CacheCapacity = 8
            })
            .Build();
        var compiler = new SafeCompiler(configuration);
        var scripts = new[]
        {
            ScriptDefinition.Create<Func<Task>>("delay", "await Task.Delay(1); return;"),
            ScriptDefinition.Create<Func<bool>>("completed", "return Task.CompletedTask.IsCompleted;")
        };

        using var batch = compiler.CompileBatch(scripts, TestContext.Current.CancellationToken);
        await batch.GetFunction<Func<Task>>("delay")();
        Assert.True(batch.GetFunction<Func<bool>>("completed")());
        Assert.Equal(8, configuration.Options.CacheCapacity);
    }

    [Fact]
    public void FluentExactMemberRegistrationPreservesOverloadRestrictions()
    {
        var method = typeof(TestService).GetMethod(nameof(TestService.Calculate), [typeof(int)])!;
        var property = typeof(TestService).GetProperty(nameof(TestService.Value))!;
        var configuration = new SafeCompilerConfigurationBuilder()
            .AllowType(typeof(TestService))
            .AllowMethod(method)
            .AllowProperty(property, allowRead: true, allowWrite: true)
            .Build();
        var compiler = new SafeCompiler(configuration);

        using var script = compiler.Compile<Func<TestService, int>>("service.Value = service.Calculate(3); return service.Value;", "service");
        Assert.Equal(6, script.Function(new TestService()));
        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<TestService, int>>("return service.Calculate(\"abc\");", "service"));
    }

    [Fact]
    public void BuildsHaveIndependentDefaultRegistriesAndDependencySnapshots()
    {
        var builder = new SafeCompilerConfigurationBuilder()
            .AddDependency(typeof(Task).Assembly);
        var first = builder.Build();
        var second = builder
            .AllowType<TestService>(TypeAccess.PublicMembers)
            .AddDependency(typeof(TestService).Assembly)
            .Build();

        Assert.NotSame(first.Types, second.Types);
        Assert.NotSame(first.Methods, second.Methods);
        Assert.NotSame(first.Properties, second.Properties);
        Assert.False(first.Types.IsAllowed(typeof(TestService)));
        Assert.True(second.Types.IsAllowed(typeof(TestService)));
        Assert.Single(first.Dependencies);
        Assert.Equal(2, second.Dependencies.Count());
    }

    [Fact]
    public void ExplicitRegistriesAreReusedAndReceiveQueuedRegistrations()
    {
        var types = new TypeRegistry();
        var methods = new MethodRegistry();
        var properties = new PropertyRegistry();
        var method = typeof(TestService).GetMethod(nameof(TestService.Calculate), [typeof(int)])!;
        var property = typeof(TestService).GetProperty(nameof(TestService.Value))!;
        var configuration = new SafeCompilerConfigurationBuilder()
            .AllowType<TestService>()
            .AllowMethod(method)
            .AllowProperty(property)
            .WithTypeRegistry(types)
            .WithMethodRegistry(methods)
            .WithPropertyRegistry(properties)
            .Build();

        Assert.Same(types, configuration.Types);
        Assert.Same(methods, configuration.Methods);
        Assert.Same(properties, configuration.Properties);
        Assert.True(types.IsAllowed(typeof(TestService)));
        Assert.True(methods.IsAllowed(method));
        Assert.True(properties.IsAllowed(property, write: false));
        Assert.False(properties.IsAllowed(property, write: true));
    }

    [Fact]
    public void DependencyRegistrationDoesNotAuthorizeTypesOrMembers()
    {
        var assemblies = new[]
        {
            typeof(TestService).Assembly,
            typeof(TestService).Assembly
        };
        var configuration = new SafeCompilerConfigurationBuilder()
            .AddDependencies(assemblies)
            .AddDependency(typeof(TestService).Assembly)
            .Build();
        var compiler = new SafeCompiler(configuration);

        Assert.Single(configuration.Dependencies);
        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<TestService, int>>("return service.Calculate(1);", "service"));
    }

    [Fact]
    public void OptionsCanBeSuppliedAndUpdatedWithoutLosingOtherSettings()
    {
        var options = new SafeCompilerOptions
        {
            MaxAstDepth = 24
        };
        var configuration = new SafeCompilerConfigurationBuilder()
            .WithOptions(options)
            .WithOptions(current => current with
            {
                CacheCapacity = 8
            })
            .Build();

        Assert.Equal(24, configuration.Options.MaxAstDepth);
        Assert.Equal(8, configuration.Options.CacheCapacity);
        Assert.Equal(new SafeCompilerOptions().CacheCapacity, options.CacheCapacity);
    }

    [Fact]
    public void InvalidOptionsAndForbiddenMembersAreStillRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SafeCompilerConfigurationBuilder().WithOptions(new SafeCompilerOptions
        {
            CacheCapacity = -1
        }));
        Assert.Throws<ArgumentException>(() => new SafeCompilerConfigurationBuilder().AllowType<Type>(TypeAccess.PublicMembers));

        var forbiddenMethod = typeof(object).GetMethod(nameof(object.GetType))!;
        var builder = new SafeCompilerConfigurationBuilder().AllowMethod(forbiddenMethod);

        Assert.Throws<ArgumentException>(() => builder.Build());
    }

    [Fact]
    public void NullValuesAreRejectedByStaticGuards()
    {
        var builder = new SafeCompilerConfigurationBuilder();

        Assert.Throws<ArgumentNullException>(() => builder.WithTypeRegistry(null!));
        Assert.Throws<ArgumentNullException>(() => builder.WithMethodRegistry(null!));
        Assert.Throws<ArgumentNullException>(() => builder.WithPropertyRegistry(null!));
        Assert.Throws<ArgumentNullException>(() => builder.WithOptions((SafeCompilerOptions)null!));
        Assert.Throws<ArgumentNullException>(() => builder.WithOptions((Func<SafeCompilerOptions, SafeCompilerOptions>)null!));
        Assert.Throws<ArgumentNullException>(() => builder.WithOptions(_ => null!));
        Assert.Throws<ArgumentNullException>(() => builder.AddDependency(null!));
        Assert.Throws<ArgumentNullException>(() => builder.AddDependencies(null!));
        Assert.Throws<ArgumentNullException>(() => builder.AllowMethod(null!));
        Assert.Throws<ArgumentNullException>(() => builder.AllowProperty(null!));
    }
}
