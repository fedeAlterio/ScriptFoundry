namespace ScriptFoundry.Tests;

public class GenericSchemaContext<TVariables> : SchemaTestContext
{
    public GenericSchemaContext(SchemaTestContext source) : base(source)
    {
    }

    public GenericSchemaServices<TVariables> Services => new(this);
}

public sealed class GenericSchemaServices<TVariables>
{
    private readonly object _context;

    public GenericSchemaServices(object context)
    {
        _context = context;
    }

    public GenericSchemaScope<TVariables> Current => new((IScriptContextVariables<TVariables>)_context);
}

public sealed class GenericSchemaScope<TVariables>
{
    private readonly IScriptContextVariables<TVariables> _context;

    public GenericSchemaScope(IScriptContextVariables<TVariables> context)
    {
        _context = context;
    }

    public string Path => "orders.o42";

    public TVariables Variables => _context.Variables;
}

public class TwoParameterSchemaContext<TFirst, TSecond> : SchemaTestContext
{
    public TwoParameterSchemaContext(SchemaTestContext source) : base(source)
    {
    }
}

public sealed class GenericContextTests
{
    [Fact]
    public void AGenericBaseContextReachesTheGeneratedVariablesThroughAHostMember()
    {
        using var schema = ScriptContextSchema.Create(new ScriptContextSchemaConfiguration
        {
            ContextBaseType = typeof(GenericSchemaContext<>),
            Variables =
            [
                new ScriptVariableDefinition("quantity", typeof(double)),
                new ScriptVariableDefinition("status", typeof(double), true)
            ]
        });
        var compiler = CreateCompilerFor(schema);
        var signature = typeof(Func<,>).MakeGenericType(schema.ContextType, typeof(string));
        var source = "context.Services.Current.Variables.status = context.Services.Current.Variables.quantity * 2; return context.Services.Current.Path;";
        using var batch = compiler.CompileBatch([ScriptDefinition.Create("this", source, signature, "context")], TestContext.Current.CancellationToken);
        var values = new SchemaTestContext(21);

        Assert.Equal("orders.o42", batch.Functions["this"].DynamicInvoke(schema.CreateContext(values)));
        Assert.Equal(42.0, values.Written);
    }

    [Fact]
    public void TheGeneratedContextImplementsTheVariablesInterfaceOfItsOwnRootNode()
    {
        using var schema = ScriptContextSchema.Create(new ScriptContextSchemaConfiguration
        {
            ContextBaseType = typeof(GenericSchemaContext<>),
            Variables = [new ScriptVariableDefinition("quantity", typeof(double))]
        });
        var rootNodeType = schema.ContextType.GetProperty("Variables")!.PropertyType;

        Assert.Equal(typeof(GenericSchemaContext<>).MakeGenericType(rootNodeType), schema.ContextType.BaseType);
        Assert.Contains(typeof(IScriptContextVariables<>).MakeGenericType(rootNodeType), schema.ContextType.GetInterfaces());
    }

    [Fact]
    public void AGenericBaseContextWithMoreThanOneTypeParameterIsRejected()
    {
        Assert.ThrowsAny<ArgumentException>(() => ScriptContextSchema.Create(new ScriptContextSchemaConfiguration
        {
            ContextBaseType = typeof(TwoParameterSchemaContext<,>),
            Variables = [new ScriptVariableDefinition("quantity", typeof(double))]
        }));
    }

    private static SafeCompiler CreateCompilerFor(ScriptContextSchema schema)
    {
        var rootNodeType = schema.ContextType.GetProperty("Variables")!.PropertyType;
        var types = new TypeRegistry();
        types.Register(typeof(SchemaTestContext), TypeAccess.PublicMembers);
        types.Register(schema.ContextType.BaseType!, TypeAccess.PublicMembers);
        types.Register(typeof(GenericSchemaServices<>).MakeGenericType(rootNodeType), TypeAccess.PublicMembers);
        types.Register(typeof(GenericSchemaScope<>).MakeGenericType(rootNodeType), TypeAccess.PublicMembers);
        foreach (var type in schema.Types)
        {
            types.Register(type, TypeAccess.PublicMembers);
        }

        return new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types
        });
    }
}
