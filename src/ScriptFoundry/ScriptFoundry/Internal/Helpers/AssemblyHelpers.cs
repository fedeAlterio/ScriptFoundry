using System.Reflection;

namespace ScriptFoundry;

internal static class AssemblyHelpers
{

    public static Assembly[] CollectScriptAssemblies(this IEnumerable<Assembly> dependencies, ScriptSignature signature, ITypeRegistry types)
    {
        return dependencies.CollectScriptAssemblies(new[]
        {
            signature
        }, types);
    }

    public static Assembly[] CollectScriptAssemblies(this IEnumerable<Assembly> dependencies, IEnumerable<ScriptSignature> signatures, ITypeRegistry types)
    {
        var assemblies = dependencies.Append(typeof(object).Assembly).ToList();

        foreach (var signature in signatures)
        {
            foreach (var parameter in signature.Parameters)
            {
                parameter.Type.AddTypeAssemblies(assemblies);
            }

            signature.ReturnType.AddTypeAssemblies(assemblies);
        }

        if (types is TypeRegistry registry)
        {
            foreach (var type in registry.RegisteredTypes)
            {
                type.AddTypeAssemblies(assemblies);
            }
        }

        var distinctAssemblies = assemblies.Distinct().ToArray();
        var hasUnsupportedDependencies = distinctAssemblies.Any(HasUnavailableMetadata);
        if (hasUnsupportedDependencies)
        {
            throw ScriptFoundryException.UnsupportedDependencies();
        }

        return distinctAssemblies;
    }

    public static Assembly? FindMatchingAssembly(this IEnumerable<Assembly> assemblies, AssemblyName name)
    {
        return assemblies.FirstOrDefault(assembly => AssemblyName.ReferenceMatchesDefinition(assembly.GetName(), name));
    }

    public static void AddTypeAssemblies(this Type type, ICollection<Assembly> assemblies)
    {
        assemblies.Add(type.Assembly);

        foreach (var argument in type.GenericTypeArguments)
        {
            argument.AddTypeAssemblies(assemblies);
        }
    }

    private static bool HasUnavailableMetadata(Assembly assembly)
    {
        return !assembly.HasRegisteredAssemblyMetadata() && (assembly.IsDynamic || string.IsNullOrEmpty(assembly.Location));
    }
}
