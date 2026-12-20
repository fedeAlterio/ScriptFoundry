using System.Reflection;

namespace ScriptFoundry;

public interface ITypeRegistry
{
    void Register(Type type);

    void Register(Type type, TypeAccess access)
    {
        ScriptFoundryException.ThrowIfTypeAccessIsInvalid(access);
        ScriptFoundryException.ThrowIfPublicMemberRegistrationIsUnsupported(access);
        Register(type);
    }

    bool IsAllowed(Type type);

    bool IsConstructorAllowed(ConstructorInfo constructor)
    {
        return false;
    }

    bool IsMethodAllowed(MethodInfo method, Type? targetType = null)
    {
        return false;
    }

    bool IsPropertyAllowed(PropertyInfo property, bool write, Type? targetType = null)
    {
        return false;
    }
}
