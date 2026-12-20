using System.Reflection;

namespace ScriptFoundry;

internal static class ReflectionConfiguration
{
    internal const BindingFlags PublicMembers = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
    internal const BindingFlags ScriptMembers = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
}
