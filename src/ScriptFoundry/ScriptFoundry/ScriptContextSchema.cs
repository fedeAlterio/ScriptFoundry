using System.Collections.Concurrent;
using System.Reflection;

namespace ScriptFoundry;

public sealed class ScriptContextSchema : IDisposable
{
    private readonly Lazy<Func<object, object>> _createContext;
    private readonly ConcurrentDictionary<(Type HostDelegate, Type ScriptDelegate), Func<Delegate, Delegate>> _hostInvokerFactories = new();
    private readonly string? _functionsTypeName;
    private ContextSchemaCompilationData? _compilationData;
    private readonly SharedScriptLoadContext _schemasCompiledTogether;
    private SharedScriptLoadContext? _loadContext;

    internal ScriptContextSchema(Assembly assembly, Type contextType, Func<Func<object, object>> createContextFactory, ContextSchemaCompilationData compilationData, string? functionsTypeName, SharedScriptLoadContext loadContext)
    {
        _functionsTypeName = functionsTypeName;
        Assembly = assembly;
        ContextType = contextType;
        _compilationData = compilationData;
        _createContext = new Lazy<Func<object, object>>(createContextFactory);
        _schemasCompiledTogether = loadContext;
        _loadContext = loadContext;
    }

    public Type ContextType { get; }

    public Assembly Assembly { get; }

    public IReadOnlyList<Type> Types => CompilationData.Types;

    internal byte[] AssemblyImage => CompilationData.AssemblyImage;

    public static ScriptContextSchema Create(ScriptContextSchemaConfiguration configuration)
    {
        ScriptFoundryException.ThrowIfNull(configuration);
        return ScriptContextSchemaHelpers.CompileContextSchemas([configuration])[0];
    }

    public static IReadOnlyList<ScriptContextSchema> CreateMany(IReadOnlyList<ScriptContextSchemaConfiguration> configurations)
    {
        ScriptFoundryException.ThrowIfNull(configurations);
        return configurations.Count == 0 ? [] : ScriptContextSchemaHelpers.CompileContextSchemas(configurations);
    }

    public ScriptVariableDefinition? VariableAccessedBy(PropertyInfo property)
    {
        return property.DeclaringType?.FullName is { } declaringTypeName
            ? CompilationData.VariablesByProperty.GetValueOrDefault(new GeneratedPropertyName(declaringTypeName, property.Name))
            : null;
    }

    public string? NodePathOf(Type nodeType)
    {
        return nodeType.FullName is { } nodeTypeName ? CompilationData.PathsByNodeTypeName.GetValueOrDefault(nodeTypeName) : null;
    }

    public string? FunctionNameCalledBy(MethodInfo method)
    {
        return _functionsTypeName != null && method.DeclaringType?.FullName == _functionsTypeName && method.DeclaringType.Assembly == Assembly ? method.Name : null;
    }

    public object CreateContext(object context)
    {
        return _createContext.Value(context);
    }

    public TDelegate CreateHostInvoker<TDelegate>(Delegate script) where TDelegate : Delegate
    {
        ScriptFoundryException.ThrowIfNull(script);
        var createHostInvoker = _hostInvokerFactories.GetOrAdd(
            (typeof(TDelegate), script.GetType()),
            static (delegateTypes, contextType) => ScriptContextSchemaHelpers.CreateHostInvokerFactory(delegateTypes.HostDelegate, delegateTypes.ScriptDelegate, contextType),
            ContextType);
        return (TDelegate)createHostInvoker(script);
    }

    public void DiscardCompilationData()
    {
        if (Interlocked.Exchange(ref _compilationData, null) is not null)
        {
            _schemasCompiledTogether.DiscardCompilationDataOfOneSchema(Assembly);
        }
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref _loadContext, null)?.Release();
    }

    private ContextSchemaCompilationData CompilationData => _compilationData ?? throw ScriptFoundryException.CompilationDataDiscarded(nameof(ScriptContextSchema));
}
