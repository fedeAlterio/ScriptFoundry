using System.Reflection;

namespace ScriptFoundry;

internal static class AssemblyLoadingHelpers
{
    public static CompiledScript<TDelegate> LoadCompiledScript<TDelegate>(this byte[] image, Assembly[] dependencies, string source, string generatedSource, string scriptId, ScriptAnalysis analysis) where TDelegate : Delegate
    {
        var context = new ScriptLoadContext(dependencies);

        try
        {
            var assembly = context.LoadImageCompiledWithoutJitOptimizations(image);
            var function = assembly.CreateScriptDelegate<TDelegate>();

            return new CompiledScript<TDelegate>(function, context, source, generatedSource, scriptId, analysis);
        }
        catch
        {
            context.Unload();
            throw;
        }
    }

    public static TDelegate CreateScriptDelegate<TDelegate>(this Assembly assembly) where TDelegate : Delegate
    {
        var typeName = CompilerConfiguration.GeneratedNamespace + "." + CompilerConfiguration.GeneratedClass;
        var scriptType = assembly.GetType(typeName, throwOnError: true)!;
        var entryPoint = scriptType.GetMethod(CompilerConfiguration.EntryPoint)!;

        return entryPoint.CreateDelegate<TDelegate>();
    }
}
