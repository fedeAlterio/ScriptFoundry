using System.Reflection;
using Microsoft.CodeAnalysis;

namespace ScriptFoundry;

internal sealed class SymbolResolver
{
    private readonly Dictionary<string, Assembly> _assembliesByName = new(StringComparer.Ordinal);

    public SymbolResolver(IReadOnlyList<Assembly> assemblies)
    {
        foreach (var assembly in assemblies)
        {
            _assembliesByName.TryAdd(assembly.GetName().Name!, assembly);
        }
    }

    public Type ResolveType(ITypeSymbol symbol)
    {
        var isUnsupported = symbol is not INamedTypeSymbol || symbol.TypeKind == TypeKind.Dynamic;
        if (isUnsupported)
        {
            throw ScriptFoundryException.UnsupportedType(symbol);
        }

        var named = (INamedTypeSymbol)symbol;

        if (named.SpecialType == SpecialType.System_Void)
        {
            return typeof(void);
        }

        var type = ResolveTypeDefinition(named);

        if (!type.IsGenericTypeDefinition)
        {
            return type;
        }

        var arguments = named.GetRuntimeTypeArguments().Select(ResolveType).ToArray();

        return type.MakeGenericType(arguments);
    }

    public MethodInfo ResolveMethod(IMethodSymbol symbol)
    {
        var isSupported = symbol.IsSupportedMethod();
        if (!isSupported)
        {
            throw ScriptFoundryException.UnsupportedMethod(symbol);
        }

        var declaringType = ResolveType(symbol.ContainingType);
        var parameters = symbol.Parameters.Select(parameter => ResolveType(parameter.Type)).ToArray();
        var returnType = ResolveType(symbol.ReturnType);

        var candidates = declaringType.GetMember(symbol.MetadataName, MemberTypes.Method, ReflectionConfiguration.ScriptMembers)
            .OfType<MethodInfo>();

        if (symbol.IsGenericMethod)
        {
            var arguments = symbol.TypeArguments.Select(ResolveType).ToArray();
            candidates = candidates
                .Where(method => method.IsGenericMethodDefinition && method.GetGenericArguments().Length == arguments.Length)
                .Select(method => method.TryBindGenericArguments(arguments))
                .OfType<MethodInfo>();
        }

        return candidates.SingleOrDefault(method => method.MatchesSignature(symbol, returnType, parameters))
            ?? throw ScriptFoundryException.UnresolvedMethod(symbol);
    }

    public PropertyInfo ResolveProperty(IPropertySymbol symbol)
    {
        var declaringType = ResolveType(symbol.ContainingType);
        var propertyType = ResolveType(symbol.Type);

        var indexTypes = symbol.Parameters.Select(parameter => ResolveType(parameter.Type)).ToArray();
        return declaringType.GetMember(symbol.MetadataName, MemberTypes.Property, ReflectionConfiguration.ScriptMembers)
            .OfType<PropertyInfo>()
            .SingleOrDefault(property => property.PropertyType == propertyType && property.GetIndexParameters().Select(parameter => parameter.ParameterType).SequenceEqual(indexTypes))
            ?? throw ScriptFoundryException.UnsupportedProperty(symbol);
    }

    public ConstructorInfo ResolveConstructor(IMethodSymbol symbol)
    {
        var hasUnsupportedParameters = symbol.Parameters.Any(parameter => parameter.RefKind != RefKind.None);
        var isUnsupported = symbol.MethodKind != MethodKind.Constructor || symbol.IsGenericMethod || hasUnsupportedParameters;
        if (isUnsupported)
        {
            throw ScriptFoundryException.UnsupportedConstructor(symbol);
        }

        var declaringType = ResolveType(symbol.ContainingType);
        var parameters = symbol.Parameters
            .Select(parameter => ResolveType(parameter.Type))
            .ToArray();

        return declaringType.GetConstructor(parameters) ?? throw ScriptFoundryException.UnsupportedConstructor(symbol);
    }

    private Type ResolveTypeDefinition(INamedTypeSymbol symbol)
    {
        var identity = symbol.ContainingAssembly.Identity;
        var assembly = _assembliesByName.GetValueOrDefault(identity.Name) ?? LoadReferencedAssembly(identity.Name);
        var metadataName = symbol.GetRuntimeMetadataName();

        return assembly?.GetType(metadataName) ?? throw ScriptFoundryException.UnresolvedType(symbol);
    }

    private Assembly? LoadReferencedAssembly(string name)
    {
        try
        {
            var assembly = System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName(name));
            _assembliesByName[name] = assembly;
            return assembly;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }
}
