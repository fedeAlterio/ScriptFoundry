using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace ScriptFoundry;

internal static class ExtensionMethodHelpers
{
    public static bool DeclaresExtensionMethods(this Type type)
    {
        return type.ExtensionMethods().Any();
    }

    public static IEnumerable<MethodInfo> ExtensionMethods(this Type type)
    {
        var isAStaticClass = type.IsClass && type.IsAbstract && type.IsSealed && !type.IsGenericType;
        if (!isAStaticClass)
        {
            return [];
        }

        return type
            .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(method => method.IsDefined(typeof(ExtensionAttribute), false))
            .Where(method => method.CanRegisterForScripts());
    }

    public static IReadOnlyList<MethodInfo> ExtensionMethodsNamed(this Type type, IReadOnlyCollection<string> names)
    {
        return type
            .ExtensionMethods()
            .Where(method => names.Count == 0 || names.Contains(method.Name))
            .ToArray();
    }

    public static string BuildExtensionImportSource(this IReadOnlyList<Type> extensionClasses)
    {
        ScriptFoundryException.ThrowIfNull(extensionClasses);
        var source = new StringBuilder();
        foreach (var extensionClass in extensionClasses)
        {
            ScriptFoundryException.ThrowIfExtensionClassIsInvalid(extensionClass);
            source.Append("using static ");
            source.Append(extensionClass.ToScriptTypeName());
            source.Append("; ");
        }

        return source.ToString();
    }
}
