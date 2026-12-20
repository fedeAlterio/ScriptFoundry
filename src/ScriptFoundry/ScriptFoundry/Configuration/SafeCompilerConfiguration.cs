using System.Reflection;

namespace ScriptFoundry;

public sealed record SafeCompilerConfiguration
{
    public ITypeRegistry Types { get; init; } = new TypeRegistry();

    public IMethodRegistry Methods { get; init; } = new MethodRegistry();

    public IPropertyRegistry Properties { get; init; } = new PropertyRegistry();

    public SafeCompilerOptions Options { get; init; } = new();

    public IReadOnlyDictionary<string, Type> TypeAliases { get; init; } = new Dictionary<string, Type>();

    public IEnumerable<Assembly> Dependencies { get; init; } = [];

    public IReadOnlyList<Type> ExtensionMethodClasses { get; init; } = [];
}
