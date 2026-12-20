namespace ScriptFoundry;

public partial class ScriptFoundryException
{
    public static void ThrowIfTypeAccessIsInvalid(TypeAccess access)
    {
        var isInvalid = access != TypeAccess.TypeOnly && access != TypeAccess.PublicMembers;
        if (isInvalid)
        {
            throw InvalidTypeAccess();
        }
    }

    internal static void ThrowIfTypeRegistrationIsInvalid(Type type, TypeAccess access)
    {
        ThrowIfNull(type);
        ThrowIfTypeAccessIsInvalid(access);

        var exposesDelegateMembers = typeof(Delegate).IsAssignableFrom(type) && access == TypeAccess.PublicMembers;
        var isInaccessible = exposesDelegateMembers || type.IsForbiddenForScripts() || (!type.IsVisible && type != typeof(void));
        if (isInaccessible)
        {
            throw InaccessibleType();
        }
    }

    internal static void ThrowIfPublicMemberRegistrationIsUnsupported(TypeAccess access)
    {
        if (access == TypeAccess.PublicMembers)
        {
            throw UnsupportedPublicMemberRegistration();
        }
    }

    private static ArgumentOutOfRangeException InvalidTypeAccess()
    {
        return new ArgumentOutOfRangeException("access", "Unknown type access mode.");
    }

    private static NotSupportedException UnsupportedPublicMemberRegistration()
    {
        return new NotSupportedException("This type registry does not support public member registration.");
    }
}
