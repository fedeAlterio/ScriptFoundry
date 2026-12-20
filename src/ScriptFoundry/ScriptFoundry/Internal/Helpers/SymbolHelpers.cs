using System.Reflection;
using Microsoft.CodeAnalysis;

namespace ScriptFoundry;

internal static class SymbolHelpers
{
    public static Type ResolveAllowedType(this SymbolResolver resolver, ITypeSymbol symbol, ITypeRegistry types)
    {
        var type = resolver.ResolveType(symbol);
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(types, type);

        return type;
    }

    public static string GetRuntimeMetadataName(this INamedTypeSymbol symbol)
    {
        var definition = symbol.OriginalDefinition;
        var name = definition.MetadataName;

        for (var parent = definition.ContainingType; parent != null; parent = parent.ContainingType)
        {
            name = parent.MetadataName + "+" + name;
        }

        if (!definition.ContainingNamespace.IsGlobalNamespace)
        {
            name = definition.ContainingNamespace.ToDisplayString() + "." + name;
        }

        return name;
    }

    public static IEnumerable<ITypeSymbol> GetRuntimeTypeArguments(this INamedTypeSymbol symbol)
    {
        if (symbol.ContainingType != null)
        {
            foreach (var argument in symbol.ContainingType.GetRuntimeTypeArguments())
            {
                yield return argument;
            }
        }

        foreach (var argument in symbol.TypeArguments)
        {
            yield return argument;
        }
    }

    public static bool IsSupportedMethod(this IMethodSymbol symbol)
    {
        var hasUnsupportedParameters = symbol.Parameters.Any(parameter => parameter.RefKind != RefKind.None);

        var isSupportedKind = symbol.MethodKind is MethodKind.Ordinary or MethodKind.UserDefinedOperator or MethodKind.Conversion;

        return symbol.ReducedFrom == null && isSupportedKind && !hasUnsupportedParameters;
    }

    public static IMethodSymbol TheStaticMethodOfAnExtensionCall(this IMethodSymbol method)
    {
        return method.ReducedFrom == null ? method : method.GetConstructedReducedFrom()!;
    }

    public static bool MatchesSignature(this MethodInfo method, IMethodSymbol symbol, Type returnType, Type[] parameters)
    {
        var hasMatchingSignature = method.ReturnType == returnType && method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(parameters);

        return method.Name == symbol.MetadataName && !method.ContainsGenericParameters && hasMatchingSignature;
    }
}
