using System.Reflection;

namespace ScriptFoundry;

internal static class ScriptPackageLoadingHelpers
{
    public static LoadedScriptPackage LoadIntoItsOwnContext(this ScriptPackageContents contents, Assembly[] dependencies)
    {
        var context = new ScriptLoadContext(dependencies);
        try
        {
            var schemaAssembly = context.LoadImageCompiledWithoutJitOptimizations(contents.SchemaImage);
            var batchAssembly = context.LoadImageCompiledWithoutJitOptimizations(contents.BatchImage);
            schemaAssembly.RejectReferencesTheHostNoLongerOffers(contents.SchemaImage);
            batchAssembly.RejectReferencesTheHostNoLongerOffers(contents.BatchImage);
            var functions = contents.Scripts.ToDictionary(
                script => script.Name,
                script => batchAssembly.CreatePackagedFunction(script, script.DelegateType.Resolve(schemaAssembly)),
                StringComparer.Ordinal);
            return new LoadedScriptPackage(context, functions);
        }
        catch
        {
            context.Unload();
            throw;
        }
    }

    public static Type ContextParameterType(this Type scriptDelegateType)
    {
        var parameters = scriptDelegateType.GetMethod(nameof(Action.Invoke))!.GetParameters();
        return parameters.Length == 0 ? throw ScriptFoundryException.InvalidHostInvoker(scriptDelegateType) : parameters[0].ParameterType;
    }

    private static Delegate CreatePackagedFunction(this Assembly batchAssembly, PackagedScriptEntry script, Type delegateType)
    {
        var scriptType = batchAssembly.GetType(CompilerConfiguration.GeneratedNamespace + "." + script.ClassName, throwOnError: true)!;
        return scriptType.GetMethod(CompilerConfiguration.EntryPoint)!.CreateDelegate(delegateType);
    }

    private static Type Resolve(this PackagedType type, Assembly schemaAssembly)
    {
        return type switch
        {
            TypeOutsideThePackage outside => Type.GetType(outside.AssemblyQualifiedName, throwOnError: true)!,
            TypeOfThePackageSchemas schema => schemaAssembly.GetType(schema.FullName, throwOnError: true)!,
            ConstructedGenericType generic => generic.Definition.Resolve(schemaAssembly).MakeGenericType([.. generic.Arguments.Select(argument => argument.Resolve(schemaAssembly))]),
            _ => throw ScriptFoundryException.InvalidScriptPackage()
        };
    }
}
