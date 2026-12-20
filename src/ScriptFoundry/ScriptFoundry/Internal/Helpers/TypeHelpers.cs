using System.Reflection;
using System.Runtime.Loader;

namespace ScriptFoundry;

internal static class TypeHelpers
{
    public static bool IsForbiddenForScripts(this Type type)
    {
        var hasUnsupportedShape = type.IsPointer || type.IsByRef || type.IsByRefLike || type.IsArray || type.IsFunctionPointer || type.ContainsGenericParameters;
        var exposesRuntimeMetadata = type == typeof(Activator) || (typeof(Delegate).IsAssignableFrom(type) && !type.IsRuntimeFunc()) || typeof(Type).IsAssignableFrom(type) || typeof(MemberInfo).IsAssignableFrom(type) || typeof(Assembly).IsAssignableFrom(type) || typeof(AssemblyLoadContext).IsAssignableFrom(type);
        var hasForbiddenArguments = type.GenericTypeArguments.Any(IsForbiddenForScripts);

        return hasUnsupportedShape || exposesRuntimeMetadata || hasForbiddenArguments;
    }

    public static bool IsSupportedAwaitable(this Type type)
    {
        if (!type.IsGenericType)
        {
            return type == typeof(Task) || type == typeof(ValueTask);
        }

        var definition = type.GetGenericTypeDefinition();
        return definition == typeof(Task<>) || definition == typeof(ValueTask<>);
    }

    public static bool IsRuntimeFunc(this Type type)
    {
        var isClosedGenericType = type.IsConstructedGenericType && !type.ContainsGenericParameters;
        if (!isClosedGenericType)
        {
            return false;
        }

        var definition = type.GetGenericTypeDefinition();

        return DelegateConfiguration.FuncDefinitions.Contains(definition);
    }

    public static bool IsDefaultGenericType(this Type type)
    {
        if (!type.IsGenericType)
        {
            return false;
        }

        var definition = type.GetGenericTypeDefinition();

        var isABudgetedRunBody = definition == typeof(Func<,>) && type.GetGenericArguments()[0] == typeof(ScriptStepBudget);

        return definition == typeof(Task<>) || definition == typeof(ValueTask<>) || definition == typeof(Nullable<>) || isABudgetedRunBody;
    }
}
