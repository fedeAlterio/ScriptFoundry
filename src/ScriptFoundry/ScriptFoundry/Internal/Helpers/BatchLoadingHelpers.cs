using System.Reflection;

namespace ScriptFoundry;

internal static class BatchLoadingHelpers
{
    public static CompiledScriptBatch LoadCompiledBatch(this byte[] image, Assembly[] dependencies,
        IReadOnlyList<BatchScript> scripts, BatchCompilationMetadata metadata, CancellationToken cancellationToken)
    {
        var loaded = image.LoadAlongsideTheSchemasOrIntoOwnContext(dependencies, scripts, CompilerConfiguration.AssemblyNamePrefix + metadata.Id.Value);
        try
        {
            var functions = loaded.Assembly.CreateBatchFunctions(scripts, cancellationToken);

            return new CompiledScriptBatch(loaded, functions, metadata);
        }
        catch
        {
            loaded.Release();
            throw;
        }
    }

    private static LoadedScriptAssembly LoadAlongsideTheSchemasOrIntoOwnContext(this byte[] image, Assembly[] dependencies, IReadOnlyList<BatchScript> scripts, string assemblyName)
    {
        var schemaContexts = scripts
            .SelectMany(script => script.Signature.Parameters)
            .Select(parameter => SharedScriptLoadContext.OwningContextOf(parameter.Type.Assembly))
            .OfType<SharedScriptLoadContext>()
            .Distinct()
            .ToArray();
        if (schemaContexts is [var schemaContext] && schemaContext.TryLoadAlongsideTheSchemas(image, assemblyName) is { } assembly)
        {
            return new LoadedScriptAssembly(assembly, schemaContext.LoadContext, schemaContext.Release);
        }

        var context = new ScriptLoadContext(dependencies);
        try
        {
            return new LoadedScriptAssembly(context.LoadImageCompiledWithoutJitOptimizations(image), context, context.Unload);
        }
        catch
        {
            context.Unload();
            throw;
        }
    }

    public static Dictionary<string, Delegate> CreateBatchFunctions(this Assembly assembly, IReadOnlyList<BatchScript> scripts,
        CancellationToken cancellationToken)
    {
        var functions = new Dictionary<string, Delegate>(StringComparer.Ordinal);
        foreach (var script in scripts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var typeName = CompilerConfiguration.GeneratedNamespace + "." + script.ClassName.Value;
            var scriptType = assembly.GetType(typeName, throwOnError: true)!;
            var method = scriptType.GetMethod(CompilerConfiguration.EntryPoint)!;
            var function = method.CreateDelegate(script.Definition.DelegateType);
            functions.Add(script.Definition.Name, function);
        }

        return functions;
    }
}
