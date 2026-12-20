using System.Reflection;
using System.Runtime.CompilerServices;

namespace ScriptFoundry;

internal static class MemberHelpers
{
    public static bool HasUnsupportedParameters(this MethodBase method)
    {
        return method.GetParameters().Any(IsUnsupportedParameter);
    }

    public static bool CanRegisterForScripts(this ConstructorInfo constructor)
    {
        var owner = constructor.DeclaringType;
        var hasAccessibleOwner = owner != null && !owner.IsAbstract && !owner.IsForbiddenForScripts();
        var hasForbiddenParameters = constructor.GetParameters().Any(parameter => parameter.ParameterType.IsForbiddenForScripts());
        var isNative = (constructor.Attributes & MethodAttributes.PinvokeImpl) != 0;

        return constructor.IsPublic && !constructor.IsStatic && !constructor.ContainsGenericParameters &&
            hasAccessibleOwner && !constructor.HasUnsupportedParameters() && !hasForbiddenParameters && !isNative;
    }

    public static bool CanRegisterForScripts(this MethodInfo method)
    {
        var hasUnsupportedSignature = (method.ContainsGenericParameters && !method.IsGenericMethodDefinition) || method.ReturnType.IsByRef || method.HasUnsupportedParameters();
        var isCallableMember = !method.IsSpecialName || method.IsSupportedOperator();
        var isOrdinaryPublicMethod = method.IsPublic && isCallableMember && method.Name != nameof(GetType);
        var isNativeMethod = (method.Attributes & MethodAttributes.PinvokeImpl) != 0;
        var hasAccessibleOwner = method.DeclaringType != null && !method.DeclaringType.IsForbiddenForScripts();

        return isOrdinaryPublicMethod && !hasUnsupportedSignature && !isNativeMethod && hasAccessibleOwner;
    }

    public static MethodInfo? TryBindGenericArguments(this MethodInfo method, Type[] arguments)
    {
        try
        {
            return method.MakeGenericMethod(arguments);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public static bool HasForbiddenSignatureType(this Type type)
    {
        if (type.IsGenericParameter)
        {
            return false;
        }

        if (!type.ContainsGenericParameters)
        {
            return type.IsForbiddenForScripts();
        }

        var hasForbiddenShape = type.IsPointer || type.IsByRef || type.IsByRefLike || type.IsArray || type.IsFunctionPointer;
        return hasForbiddenShape || type.GenericTypeArguments.Any(argument => argument.HasForbiddenSignatureType());
    }

    public static bool IsSupportedOperator(this MethodInfo method)
    {
        return method.IsStatic && method.IsSpecialName && OperatorConfiguration.SupportedNames.Contains(method.Name);
    }

    public static bool CanRegisterForScripts(this PropertyInfo property, bool allowRead, bool allowWrite)
    {
        var hasUnsupportedSignature = property.GetIndexParameters().Any(parameter => parameter.ParameterType.IsByRef || parameter.IsOptional) || property.PropertyType.IsByRef;
        var hasAccessibleOwner = property.DeclaringType != null && !property.DeclaringType.IsForbiddenForScripts();
        var canRead = !allowRead || property.GetMethod?.IsPublic == true;
        var canWrite = !allowWrite || property.SetMethod?.IsPublic == true && !property.HasInitOnlySetter();

        return !hasUnsupportedSignature && hasAccessibleOwner && canRead && canWrite;
    }

    public static bool HasInitOnlySetter(this PropertyInfo property)
    {
        return property.SetMethod?.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)) == true;
    }

    private static bool IsUnsupportedParameter(ParameterInfo parameter)
    {
        var isOptionalWithoutDefault = parameter.IsOptional && !parameter.HasDefaultValue;
        var isFilledByTheCaller = parameter.IsDefined(typeof(System.Runtime.CompilerServices.CallerMemberNameAttribute))
            || parameter.IsDefined(typeof(System.Runtime.CompilerServices.CallerFilePathAttribute))
            || parameter.IsDefined(typeof(System.Runtime.CompilerServices.CallerLineNumberAttribute))
            || parameter.IsDefined(typeof(System.Runtime.CompilerServices.CallerArgumentExpressionAttribute));

        var isParamsCollection = parameter.IsDefined(typeof(ParamArrayAttribute)) || parameter.IsDefined(typeof(System.Runtime.CompilerServices.ParamCollectionAttribute));

        return parameter.ParameterType.IsByRef || isOptionalWithoutDefault || isFilledByTheCaller || isParamsCollection;
    }
}
