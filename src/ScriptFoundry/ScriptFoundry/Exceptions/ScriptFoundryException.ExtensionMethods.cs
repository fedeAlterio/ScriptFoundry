using System.Reflection;

namespace ScriptFoundry;

public partial class ScriptFoundryException
{
    internal static void ThrowIfExtensionClassIsInvalid(Type extensionClass)
    {
        ThrowIfNull(extensionClass);
        var isUsable = extensionClass.IsVisible && !extensionClass.IsForbiddenForScripts() && extensionClass.DeclaresExtensionMethods();
        if (!isUsable)
        {
            throw NoExtensionMethods(extensionClass);
        }
    }

    internal static void ThrowIfNoExtensionMethodIsNamed(Type extensionClass, IReadOnlyCollection<string> names, IReadOnlyList<MethodInfo> methods)
    {
        var missingNames = names
            .Where(name => methods.All(method => method.Name != name))
            .ToArray();

        var authorizesNothingOrMissesANamedMethod = methods.Count == 0 || missingNames.Length != 0;
        if (authorizesNothingOrMissesANamedMethod)
        {
            throw MissingExtensionMethods(extensionClass, missingNames);
        }
    }

    private static ArgumentException NoExtensionMethods(Type extensionClass)
    {
        return new ArgumentException($"{extensionClass} is not a public static class that declares extension methods scripts can call.", nameof(extensionClass));
    }

    private static ArgumentException MissingExtensionMethods(Type extensionClass, IReadOnlyCollection<string> missingNames)
    {
        return new ArgumentException($"{extensionClass} declares no extension method scripts can call named: {string.Join(", ", missingNames)}.", "methodNames");
    }
}
