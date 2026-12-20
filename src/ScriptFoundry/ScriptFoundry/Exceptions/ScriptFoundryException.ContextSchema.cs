namespace ScriptFoundry;

public partial class ScriptFoundryException
{
    internal static void ThrowIfContextBaseTypeIsInvalid(Type contextBaseType)
    {
        if (!contextBaseType.IsGenericTypeDefinition)
        {
            return;
        }

        var typeParameters = contextBaseType.GetGenericArguments();
        var hasOneUnconstrainedTypeParameter = typeParameters.Length == 1
            && typeParameters[0].GetGenericParameterConstraints().Length == 0
            && typeParameters[0].GenericParameterAttributes == System.Reflection.GenericParameterAttributes.None;

        var derivesFromANonGenericSource = contextBaseType.IsClass && contextBaseType.BaseType is { IsGenericType: false } source && source != typeof(object);
        var isValid = hasOneUnconstrainedTypeParameter && derivesFromANonGenericSource && !contextBaseType.IsNested;
        if (!isValid)
        {
            throw InvalidGenericContextBaseType(contextBaseType);
        }
    }

    private static ArgumentException InvalidGenericContextBaseType(Type contextBaseType)
    {
        return new ArgumentException($"A generic context base type must be a top-level class with exactly one unconstrained type parameter, the generated variables node, and derive from a non-generic context: {contextBaseType}.", nameof(ScriptContextSchemaConfiguration.ContextBaseType));
    }
}
