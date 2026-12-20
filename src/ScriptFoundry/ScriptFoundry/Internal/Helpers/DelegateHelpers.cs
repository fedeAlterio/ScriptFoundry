using System.Reflection;

namespace ScriptFoundry;

internal static class DelegateHelpers
{
    public static ScriptSignature CreateScriptSignature<TDelegate>(this ITypeRegistry types, string[] names) where TDelegate : Delegate
    {
        return types.CreateScriptSignature(typeof(TDelegate), names);
    }

    public static ScriptSignature CreateScriptSignature(this ITypeRegistry types, Type delegateType, string[] names)
    {
        var invoke = delegateType.GetFuncInvocation();
        var parameters = invoke.CreateScriptParameters(names);
        ScriptCompilationException.ThrowIfParametersAreNotAllowed(parameters, types);
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(types, invoke.ReturnType, "Return type");

        return new ScriptSignature(Array.AsReadOnly(parameters), invoke.ReturnType, invoke.ReturnType.IsSupportedAwaitable());
    }

    private static MethodInfo GetFuncInvocation(this Type delegateType)
    {
        ScriptFoundryException.ThrowIfDelegateIsNotFunc(delegateType);

        return delegateType.GetMethod(nameof(Func<>.Invoke))!;
    }

    private static ScriptParameter[] CreateScriptParameters(this MethodInfo invoke, string[] names)
    {
        var arguments = invoke.GetParameters();
        var hasInvalidNames = names.Length != 0 && names.Length != arguments.Length;
        if (hasInvalidNames)
        {
            throw ScriptFoundryException.InvalidParameterCount();
        }

        var parameters = arguments.Select((parameter, index) => new ScriptParameter(
            names.Length == 0 ? "arg" + index : names[index], parameter.ParameterType)).ToArray();
        ScriptFoundryException.ThrowIfParameterNamesAreNotUnique(parameters);

        return parameters;
    }
}
