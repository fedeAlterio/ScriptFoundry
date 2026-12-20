using ScriptFoundry.Tests.Configuration;

namespace ScriptFoundry.Tests.Helpers;

internal static class CompilerTestHelpers
{
    public static (SafeCompiler Compiler, TypeRegistry Types, MethodRegistry Methods, PropertyRegistry Properties) CreateCompilerContext()
    {
        var types = new TypeRegistry();
        types.Register(typeof(TestService));

        var methods = CreateMethodRegistry();
        var properties = CreatePropertyRegistry();

        return (new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = types,
            Methods = methods,
            Properties = properties
        }), types, methods, properties);
    }

    private static MethodRegistry CreateMethodRegistry()
    {
        var methods = new MethodRegistry();
        foreach (var name in TestConfiguration.RegisteredServiceMethods)
        {
            methods.Register(typeof(TestService).GetMethod(name, [typeof(int)])!);
        }

        methods.Register(typeof(TestService).GetMethod(nameof(TestService.WaitAsync))!);

        return methods;
    }

    private static PropertyRegistry CreatePropertyRegistry()
    {
        var properties = new PropertyRegistry();
        properties.Register(typeof(TestService).GetProperty(nameof(TestService.Value))!, allowWrite: true);

        return properties;
    }
}
