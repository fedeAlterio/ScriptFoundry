using System.Reflection;
using System.Runtime.CompilerServices;

namespace ScriptFoundry;

internal sealed class SharedScriptLoadContext(ScriptLoadContext loadContext, int references)
{
    private static readonly ConditionalWeakTable<Assembly, SharedScriptLoadContext> _contextsBySchemaAssembly = new();
    private readonly object _lock = new();
    private readonly HashSet<string> _loadedAssemblyNames = new(StringComparer.Ordinal);
    private int _references = references;
    private int _schemasKeepingTheirCompilationData = references;

    public ScriptLoadContext LoadContext => loadContext;

    public static SharedScriptLoadContext? OwningContextOf(Assembly assembly)
    {
        return _contextsBySchemaAssembly.TryGetValue(assembly, out var context) ? context : null;
    }

    public void RegisterSchemaAssembly(Assembly assembly)
    {
        _contextsBySchemaAssembly.AddOrUpdate(assembly, this);
        _loadedAssemblyNames.Add(assembly.GetName().Name!);
    }

    public Assembly? TryLoadAlongsideTheSchemas(byte[] image, string assemblyName)
    {
        lock (_lock)
        {
            if (_references == 0 || _loadedAssemblyNames.Count >= CompilerConfiguration.MaximumAssembliesLoadedAlongsideTheSchemas || !_loadedAssemblyNames.Add(assemblyName))
            {
                return null;
            }

            var assembly = loadContext.LoadImageCompiledWithoutJitOptimizations(image);
            _references++;
            return assembly;
        }
    }

    public void DiscardCompilationDataOfOneSchema(Assembly schemaAssembly)
    {
        bool wasTheLastSchemaKeepingIt;
        lock (_lock)
        {
            wasTheLastSchemaKeepingIt = --_schemasKeepingTheirCompilationData == 0;
        }

        if (wasTheLastSchemaKeepingIt)
        {
            schemaAssembly.UnregisterAssemblyMetadata();
        }
    }

    public void Release()
    {
        bool isLastReference;
        lock (_lock)
        {
            isLastReference = --_references == 0;
        }

        if (isLastReference)
        {
            loadContext.Unload();
        }
    }
}
