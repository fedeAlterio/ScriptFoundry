using System.Reflection;
using System.Runtime.CompilerServices;

namespace ScriptFoundry;

internal static class PublicMemberCacheHelpers
{
    private static readonly ConditionalWeakTable<Type, SupportedPublicMembers> _membersByType = new();

    public static SupportedPublicMembers GetCachedSupportedPublicMembers(this Type type)
    {
        return type.Assembly.IsCollectible
            ? DiscoverSupportedPublicMembers(type)
            : _membersByType.GetValue(type, DiscoverSupportedPublicMembers);
    }

    private static SupportedPublicMembers DiscoverSupportedPublicMembers(Type type)
    {
        return new SupportedPublicMembers(
            [.. type.GetSupportedPublicConstructors()],
            [.. type.GetSupportedPublicMethods()],
            [.. type.GetSupportedPublicProperties()]);
    }
}

internal sealed record SupportedPublicMembers(
    ConstructorInfo[] Constructors,
    MethodInfo[] Methods,
    (PropertyInfo Property, bool Read, bool Write)[] Properties);
