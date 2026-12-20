using System.Reflection;

namespace ScriptFoundry;

public partial class ScriptFoundryException
{
    internal static ScriptCompilationException UnsupportedConstructor(object? symbol)
    {
        return ScriptCompilationException.Security($"Unsupported or unresolved constructor: {symbol}.");
    }

    internal static ScriptCompilationException ConstructorNotAllowed(ConstructorInfo constructor)
    {
        return ScriptCompilationException.Security($"Constructor is not registered: {constructor}.");
    }

    internal static ScriptCompilationException UnsupportedObjectInitializer()
    {
        return ScriptCompilationException.Security("Only object initializers that set properties of the created object are supported; nested and collection initializers are not.");
    }

    internal static ScriptCompilationException UnsupportedCollectionExpression(Type? collectionType)
    {
        return ScriptCompilationException.Security($"Collection expressions are supported only for interface targets such as IReadOnlyList<T>, without spreads: {collectionType}.");
    }
}

public sealed partial class ScriptCompilationException
{
    internal static void ThrowIfConstructorCallIsNotAllowed(ConstructorCallNode call, ITypeRegistry types)
    {
        var constructor = call.Constructor;
        var hasMatchingSignature = call.Type == constructor.DeclaringType && constructor.GetParameters().Length == call.Arguments.Count;
        var isAllowed = hasMatchingSignature && constructor.CanRegisterForScripts() && types.IsConstructorAllowed(constructor);
        if (!isAllowed)
        {
            throw ScriptFoundryException.ConstructorNotAllowed(constructor);
        }

        ThrowIfTypeIsNotAllowed(types, call.Type);
        foreach (var parameter in constructor.GetParameters())
        {
            ThrowIfTypeIsNotAllowed(types, parameter.ParameterType);
        }
    }
}
