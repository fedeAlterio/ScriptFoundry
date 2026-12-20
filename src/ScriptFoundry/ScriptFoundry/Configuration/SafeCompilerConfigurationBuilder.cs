using System.Reflection;

namespace ScriptFoundry;

public sealed class SafeCompilerConfigurationBuilder
{
    private readonly List<Action<SafeCompilerConfiguration>> _registrations = new();
    private readonly Dictionary<string, Type> _typeAliases = new(StringComparer.Ordinal);
    private readonly List<Assembly> _dependencies = new();
    private readonly List<Type> _extensionMethodClasses = new();
    private ITypeRegistry? _types;
    private IMethodRegistry? _methods;
    private IPropertyRegistry? _properties;
    private SafeCompilerOptions _options = new();

    public SafeCompilerConfigurationBuilder AllowType<T>(TypeAccess access = TypeAccess.TypeOnly)
    {
        return AllowType(typeof(T), access);
    }

    public SafeCompilerConfigurationBuilder AllowType(Type type, TypeAccess access = TypeAccess.TypeOnly)
    {
        ScriptFoundryException.ThrowIfTypeRegistrationIsInvalid(type, access);
        _registrations.Add(configuration => configuration.Types.Register(type, access));
        var exposesExtensionMethods = access == TypeAccess.PublicMembers && type.DeclaresExtensionMethods();
        if (exposesExtensionMethods)
        {
            _extensionMethodClasses.Add(type);
        }

        return this;
    }

    public SafeCompilerConfigurationBuilder AllowExtensionMethods(Type extensionClass, params string[] methodNames)
    {
        ScriptFoundryException.ThrowIfExtensionClassIsInvalid(extensionClass);
        ScriptFoundryException.ThrowIfNull(methodNames);
        var methods = extensionClass.ExtensionMethodsNamed(methodNames);
        ScriptFoundryException.ThrowIfNoExtensionMethodIsNamed(extensionClass, methodNames, methods);

        AllowType(extensionClass);
        foreach (var method in methods)
        {
            AllowMethod(method);
        }

        _extensionMethodClasses.Add(extensionClass);

        return this;
    }

    public SafeCompilerConfigurationBuilder WithTypeAlias(string name, Type type)
    {
        ScriptFoundryException.ThrowIfNull(type);
        _ = new ScriptIdentifier(name);
        _typeAliases[name] = type;
        return this;
    }

    public SafeCompilerConfigurationBuilder AllowMethod(MethodInfo method)
    {
        ScriptFoundryException.ThrowIfNull(method);
        _registrations.Add(configuration => configuration.Methods.Register(method));

        return this;
    }

    public SafeCompilerConfigurationBuilder AllowProperty(PropertyInfo property, bool allowRead = true, bool allowWrite = false)
    {
        ScriptFoundryException.ThrowIfNull(property);
        _registrations.Add(configuration => configuration.Properties.Register(property, allowRead, allowWrite));

        return this;
    }

    public SafeCompilerConfigurationBuilder WithTypeRegistry(ITypeRegistry types)
    {
        ScriptFoundryException.ThrowIfNull(types);
        _types = types;

        return this;
    }

    public SafeCompilerConfigurationBuilder WithMethodRegistry(IMethodRegistry methods)
    {
        ScriptFoundryException.ThrowIfNull(methods);
        _methods = methods;

        return this;
    }

    public SafeCompilerConfigurationBuilder WithPropertyRegistry(IPropertyRegistry properties)
    {
        ScriptFoundryException.ThrowIfNull(properties);
        _properties = properties;

        return this;
    }

    public SafeCompilerConfigurationBuilder WithOptions(SafeCompilerOptions options)
    {
        ScriptFoundryException.ThrowIfOptionsAreInvalid(options);
        _options = options;

        return this;
    }

    public SafeCompilerConfigurationBuilder WithOptions(Func<SafeCompilerOptions, SafeCompilerOptions> configure)
    {
        ScriptFoundryException.ThrowIfNull(configure);

        return WithOptions(configure(_options));
    }

    public SafeCompilerConfigurationBuilder AddDependency(Assembly assembly)
    {
        ScriptFoundryException.ThrowIfNull(assembly);
        _dependencies.Add(assembly);

        return this;
    }

    public SafeCompilerConfigurationBuilder AddDependencies(IEnumerable<Assembly> assemblies)
    {
        ScriptFoundryException.ThrowIfNull(assemblies);
        var snapshot = assemblies.ToArray();
        foreach (var assembly in snapshot)
        {
            ScriptFoundryException.ThrowIfNull(assembly);
        }

        _dependencies.AddRange(snapshot);

        return this;
    }

    public SafeCompilerConfiguration Build()
    {
        var defaults = new SafeCompilerConfiguration();
        var configuration = defaults with
        {
            Types = _types ?? defaults.Types,
            Methods = _methods ?? defaults.Methods,
            Properties = _properties ?? defaults.Properties,
            Options = _options,
            TypeAliases = new Dictionary<string, Type>(_typeAliases, StringComparer.Ordinal),
            Dependencies = Array.AsReadOnly(_dependencies.Distinct().ToArray()),
            ExtensionMethodClasses = Array.AsReadOnly(_extensionMethodClasses.Distinct().ToArray())
        };
        ScriptFoundryException.ThrowIfConfigurationIsInvalid(configuration);

        foreach (var register in _registrations)
        {
            register(configuration);
        }

        return configuration;
    }
}
