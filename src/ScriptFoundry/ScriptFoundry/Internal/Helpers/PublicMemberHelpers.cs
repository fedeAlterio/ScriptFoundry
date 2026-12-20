using System.Reflection;

namespace ScriptFoundry;

internal static class PublicMemberHelpers
{
    public static IEnumerable<ConstructorInfo> GetSupportedPublicConstructors(this Type type)
    {
        return type
            .GetConstructors(ReflectionConfiguration.ScriptMembers)
            .Where(constructor => constructor.CanRegisterForScripts());
    }

    public static IEnumerable<MethodInfo> GetSupportedPublicMethods(this Type type)
    {
        return type.GetPublicMemberSources().SelectMany(source => source.GetMethods(ReflectionConfiguration.PublicMembers))
            .Where(IsSupportedPublicMethod).Select(GetDeclaringMethod).Distinct();
    }

    public static IEnumerable<(PropertyInfo Property, bool Read, bool Write)> GetSupportedPublicProperties(this Type type)
    {
        var properties = type.GetPublicMemberSources().SelectMany(source => source.GetProperties(ReflectionConfiguration.PublicMembers)).Distinct();
        foreach (var property in properties)
        {
            var canRead = property.GetMethod?.IsPublic == true;
            var canWrite = property.SetMethod?.IsPublic == true && !property.HasInitOnlySetter();
            var hasPublicAccessor = canRead || canWrite;
            var isSupported = hasPublicAccessor && property.CanRegisterForScripts(canRead, canWrite) && !property.PropertyType.IsForbiddenForScripts();
            if (isSupported)
            {
                yield return (property.GetDeclaringProperty(), canRead, canWrite);
            }
        }
    }

    public static bool AllowsMethod(this ITypeRegistry types, IMethodRegistry methods, MethodInfo method, Type? targetType)
    {
        return methods.IsAllowed(method) || types.IsMethodAllowed(method, targetType);
    }

    public static bool AllowsProperty(this ITypeRegistry types, IPropertyRegistry properties, PropertyInfo property, bool write, Type? targetType)
    {
        return properties.IsAllowed(property, write) || types.IsPropertyAllowed(property, write, targetType);
    }

    public static bool AllowsPropertyInitialization(this ITypeRegistry types, IPropertyRegistry properties, PropertyInfo property, Type createdType)
    {
        var hasPublicInstanceSetter = property.SetMethod is { IsPublic: true, IsStatic: false };
        var canBeSetAnywhere = types.AllowsProperty(properties, property, true, createdType);
        var isReadableInitOnlyProperty = property.HasInitOnlySetter() && types.AllowsProperty(properties, property, false, createdType);

        return hasPublicInstanceSetter && (canBeSetAnywhere || isReadableInitOnlyProperty);
    }

    public static bool AllowsReceiver(this Type exposedType, Type? targetType)
    {
        return targetType != null && exposedType.IsAssignableFrom(targetType);
    }

    public static bool AllowsPropertyAccessor(this KeyValuePair<Type, (bool Read, bool Write)> exposure,
        MethodInfo? accessor, Type? targetType, bool write)
    {
        var hasPermission = write ? exposure.Value.Write : exposure.Value.Read;
        var hasReceiver = accessor?.IsStatic == true || exposure.Key.AllowsReceiver(targetType);

        return hasPermission && accessor != null && hasReceiver;
    }

    private static MethodInfo GetDeclaringMethod(MethodInfo method)
    {
        return method.DeclaringType!.GetMethods(ReflectionConfiguration.ScriptMembers)
            .Single(candidate => candidate.MetadataToken == method.MetadataToken);
    }

    public static bool IsSupportedPublicMethod(this MethodInfo method)
    {
        var hasForbiddenParameters = method.GetParameters().Any(parameter => parameter.ParameterType.HasForbiddenSignatureType());
        var hasForbiddenReturnType = method.ReturnType.HasForbiddenSignatureType();

        return method.CanRegisterForScripts() && !hasForbiddenParameters && !hasForbiddenReturnType;
    }

    private static IEnumerable<Type> GetPublicMemberSources(this Type type)
    {
        yield return type;

        if (type.IsInterface)
        {
            foreach (var inherited in type.GetInterfaces())
            {
                yield return inherited;
            }
        }
    }

    private static PropertyInfo GetDeclaringProperty(this PropertyInfo property)
    {
        return property.DeclaringType!.GetProperties(ReflectionConfiguration.ScriptMembers)
            .Single(candidate => candidate.MetadataToken == property.MetadataToken);
    }
}
