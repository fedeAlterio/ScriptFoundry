using System.Collections.Concurrent;
using System.Reflection;

namespace ScriptFoundry;

public sealed class MethodRegistry : IMethodRegistry
{
    private readonly ConcurrentDictionary<MethodInfo, byte> _methods = new();

    public MethodRegistry()
    {
        foreach (var method in TypeRegistryConfiguration.DefaultMethods)
        {
            _methods.TryAdd(method, 0);
        }
    }

    public void Register(MethodInfo method)
    {
        ScriptFoundryException.ThrowIfNull(method);

        var canRegister = method.CanRegisterForScripts();
        if (!canRegister)
        {
            throw ScriptFoundryException.InvalidMethodRegistration();
        }

        _methods.TryAdd(method, 0);
    }

    public bool IsAllowed(MethodInfo method)
    {
        return _methods.ContainsKey(method) || (method.IsGenericMethod && _methods.ContainsKey(method.GetGenericMethodDefinition()));
    }
}

public sealed class TypeRegistry : ITypeRegistry
{
    private readonly ConcurrentDictionary<Type, TypeAccess> _types = new();
    private readonly ConcurrentDictionary<ConstructorInfo, byte> _publicConstructors = new();
    private readonly ConcurrentDictionary<MethodInfo, ConcurrentDictionary<Type, byte>> _publicMethods = new();
    private readonly ConcurrentDictionary<PropertyInfo, ConcurrentDictionary<Type, (bool Read, bool Write)>> _publicProperties = new();
    private readonly ConcurrentDictionary<Type, byte> _generatedTypesWithPublicMembers = new();

    public TypeRegistry()
    {
        RegisterDefaultTypes();
    }

    internal IEnumerable<Type> RegisteredTypes => _types.Keys;

    public void Register(Type type)
    {
        Register(type, TypeAccess.TypeOnly);
    }

    public void Register(Type type, TypeAccess access)
    {
        ScriptFoundryException.ThrowIfTypeRegistrationIsInvalid(type, access);
        _types.AddOrUpdate(type, access, (_, current) => current == TypeAccess.PublicMembers ? current : access);

        if (access == TypeAccess.PublicMembers && type.Assembly.IsCollectible)
        {
            _generatedTypesWithPublicMembers.TryAdd(type, 0);
        }
        else if (access == TypeAccess.PublicMembers)
        {
            RegisterPublicMembers(type);
        }
    }

    public bool IsAllowed(Type type)
    {
        var isForbidden = type.IsForbiddenForScripts();
        if (isForbidden)
        {
            return false;
        }

        var isRegistered = _types.ContainsKey(type) || type.IsDefaultGenericType();
        var hasAllowedArguments = !type.IsGenericType || type.GetGenericArguments().All(IsAllowed);

        return isRegistered && hasAllowedArguments;
    }

    public bool IsMethodAllowed(MethodInfo method, Type? targetType = null)
    {
        var registration = method.IsGenericMethod ? method.GetGenericMethodDefinition() : method;
        if (IsDeclaredByAGeneratedTypeWithPublicMembers(registration))
        {
            return registration.IsSupportedPublicMethod() && (method.IsStatic || registration.DeclaringType!.AllowsReceiver(targetType));
        }

        var isRegistered = _publicMethods.TryGetValue(registration, out var exposures);
        if (!isRegistered)
        {
            return false;
        }

        return method.IsStatic || exposures!.Keys.Any(type => type.AllowsReceiver(targetType));
    }

    public bool IsConstructorAllowed(ConstructorInfo constructor)
    {
        return IsDeclaredByAGeneratedTypeWithPublicMembers(constructor)
            ? constructor.CanRegisterForScripts()
            : _publicConstructors.ContainsKey(constructor);
    }

    public bool IsPropertyAllowed(PropertyInfo property, bool write, Type? targetType = null)
    {
        if (IsDeclaredByAGeneratedTypeWithPublicMembers(property))
        {
            return IsSupportedPropertyOfGeneratedType(property, write, targetType);
        }

        var isRegistered = _publicProperties.TryGetValue(property, out var exposures);
        if (!isRegistered)
        {
            return false;
        }

        var accessor = write ? property.SetMethod : property.GetMethod;
        return exposures!.Any(entry => entry.AllowsPropertyAccessor(accessor, targetType, write));
    }

    private bool IsDeclaredByAGeneratedTypeWithPublicMembers(MemberInfo member)
    {
        return member.DeclaringType is { } declaringType && _generatedTypesWithPublicMembers.ContainsKey(declaringType);
    }

    private static bool IsSupportedPropertyOfGeneratedType(PropertyInfo property, bool write, Type? targetType)
    {
        var accessor = write ? property.SetMethod : property.GetMethod;
        var canRead = property.GetMethod?.IsPublic == true;
        var canWrite = property.SetMethod?.IsPublic == true;
        var isSupported = accessor?.IsPublic == true && property.CanRegisterForScripts(canRead, canWrite) && !property.PropertyType.IsForbiddenForScripts();
        return isSupported && (accessor!.IsStatic || property.DeclaringType!.AllowsReceiver(targetType));
    }

    private void RegisterDefaultTypes()
    {
        foreach (var type in TypeRegistryConfiguration.DefaultTypes)
        {
            _types.TryAdd(type, TypeAccess.TypeOnly);
        }
    }

    private void RegisterPublicMembers(Type type)
    {
        var members = type.GetCachedSupportedPublicMembers();
        foreach (var constructor in members.Constructors)
        {
            _publicConstructors.TryAdd(constructor, 0);
        }

        foreach (var method in members.Methods)
        {
            _types.TryAdd(method.DeclaringType!, TypeAccess.TypeOnly);
            _publicMethods.GetOrAdd(method, _ => new()).TryAdd(type, 0);
        }

        foreach (var entry in members.Properties)
        {
            _types.TryAdd(entry.Property.DeclaringType!, TypeAccess.TypeOnly);
            _publicProperties.GetOrAdd(entry.Property, _ => new()).TryAdd(type, (entry.Read, entry.Write));
        }
    }
}

public sealed class PropertyRegistry : IPropertyRegistry
{
    private readonly ConcurrentDictionary<PropertyInfo, (bool Read, bool Write)> _properties = new();

    public void Register(PropertyInfo property, bool allowRead = true, bool allowWrite = false)
    {
        ScriptFoundryException.ThrowIfNull(property);

        var canRegister = property.CanRegisterForScripts(allowRead, allowWrite);
        if (!canRegister)
        {
            throw ScriptFoundryException.InvalidPropertyRegistration();
        }

        _properties.AddOrUpdate(property, (allowRead, allowWrite), (_, current) => (current.Read || allowRead, current.Write || allowWrite));
    }

    public bool IsAllowed(PropertyInfo property, bool write)
    {
        var isRegistered = _properties.TryGetValue(property, out var access);

        return isRegistered && (write ? access.Write : access.Read);
    }
}
