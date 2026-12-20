using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;

namespace ScriptFoundry;

internal static class ScriptContextSchemaHelpers
{
    private const string FunctionsTypeName = "ContextFunctions";
    private const string FunctionsMemberName = "Functions";

    public static IReadOnlyList<ScriptContextSchema> CompileContextSchemas(IReadOnlyList<ScriptContextSchemaConfiguration> configurations)
    {
        foreach (var configuration in configurations)
        {
            ScriptFoundryException.ThrowIfContextBaseTypeIsInvalid(configuration.ContextBaseType);
        }

        var namespaceNames = configurations.Select(_ => "ScriptFoundryContext_" + Guid.NewGuid().ToString("N")).ToArray();
        var descriptions = configurations.Select(ToContextDescription).ToArray();
        var roots = descriptions.Select(BuildSchemaTree).ToArray();
        var trees = descriptions.Select((description, index) => CSharpSyntaxTree.ParseText(
            ScriptContextSourceWriter.WriteContextSource(description, roots[index], namespaceNames[index]),
            CompilerConfiguration.ParseOptions)).ToArray();
        var assemblies = CollectContextSchemaAssemblies(configurations);
        var compilation = trees.CreateCompilation(assemblies, "ScriptFoundryContext_" + Guid.NewGuid().ToString("N"));
        var image = compilation.EmitImage(CancellationToken.None);
        var loadContext = new ScriptLoadContext(assemblies);
        try
        {
            var assembly = loadContext.LoadImageCompiledWithoutJitOptimizations(image);
            assembly.RegisterAssemblyMetadata(image);
            var shared = new SharedScriptLoadContext(loadContext, configurations.Count);
            shared.RegisterSchemaAssembly(assembly);
            return configurations
                .Select((configuration, index) => CreateLoadedContextSchema(configuration, descriptions[index], roots[index], assembly, image, namespaceNames[index], shared))
                .ToArray();
        }
        catch
        {
            loadContext.Unload();
            throw;
        }
    }

    public static Func<Delegate, Delegate> CreateHostInvokerFactory(Type hostDelegateType, Type scriptDelegateType, Type contextType)
    {
        var hostSignature = hostDelegateType.GetMethod(nameof(Action.Invoke))!;
        var scriptParameters = scriptDelegateType.GetMethod(nameof(Action.Invoke))!.GetParameters();
        var hostParameters = hostSignature.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType, parameter.Name)).ToArray();
        var receivesTheContextFirst = scriptParameters.Length == hostParameters.Length && scriptParameters.Length != 0 && scriptParameters[0].ParameterType == contextType;
        var constructor = receivesTheContextFirst ? contextType.GetConstructor([hostParameters[0].Type]) : null;
        if (constructor == null)
        {
            throw ScriptFoundryException.InvalidHostInvoker(hostDelegateType);
        }

        var untypedScript = Expression.Parameter(typeof(Delegate), "script");
        var script = Expression.Variable(scriptDelegateType, "typedScript");
        var arguments = scriptParameters.Select((parameter, index) => index == 0
            ? (Expression)Expression.New(constructor, hostParameters[0])
            : Expression.Convert(hostParameters[index], parameter.ParameterType));
        Expression call = Expression.Invoke(script, arguments);
        var body = hostSignature.ReturnType == typeof(void) || hostSignature.ReturnType == call.Type ? call : Expression.Convert(call, hostSignature.ReturnType);
        var hostInvoker = Expression.Lambda(hostDelegateType, body, hostParameters);
        var factoryBody = Expression.Block(
            typeof(Delegate),
            [script],
            Expression.Assign(script, Expression.Convert(untypedScript, scriptDelegateType)),
            hostInvoker);
        return Expression.Lambda<Func<Delegate, Delegate>>(factoryBody, untypedScript).Compile();
    }

    private static Assembly[] CollectContextSchemaAssemblies(IReadOnlyList<ScriptContextSchemaConfiguration> configurations)
    {
        var signatures = configurations.Select(configuration => new ScriptSignature([], configuration.ContextSourceType(), false));
        var dependencies = configurations
            .SelectMany(configuration => configuration.Variables.Select(variable => variable.Type.Assembly)
                .Concat(configuration.Functions.SelectMany(function => function.Parameters.Select(parameter => parameter.Type.Assembly).Append(function.ReturnType.Assembly)))
                .Append(configuration.ContextBaseType.Assembly))
            .Distinct()
            .ToArray();

        return dependencies.CollectScriptAssemblies(signatures, new TypeRegistry());
    }

    private static ScriptContextSchema CreateLoadedContextSchema(ScriptContextSchemaConfiguration configuration, ScriptContextDescription description, ScriptContextSchemaTreeNode root, Assembly assembly, byte[] image, string namespaceName, SharedScriptLoadContext loadContext)
    {
        var contextType = assembly.GetType(namespaceName + ".Context")!;
        var variablesByPath = configuration.Variables.ToDictionary(variable => variable.Path, StringComparer.Ordinal);
        var variablesByProperty = new Dictionary<GeneratedPropertyName, ScriptVariableDefinition>();
        var pathsByNodeTypeName = new Dictionary<string, string>(StringComparer.Ordinal);
        AddGeneratedMembers(root, string.Empty, namespaceName, variablesByPath, variablesByProperty, pathsByNodeTypeName);
        if (description.RootMembers is RootMembersAreContextMembers rootMembers)
        {
            AddRootMembersOfContext(root, contextType.FullName!, rootMembers, variablesByPath, variablesByProperty);
        }

        var compilationData = new ContextSchemaCompilationData(
            variablesByProperty,
            pathsByNodeTypeName,
            Array.AsReadOnly(assembly.GetExportedTypes().Where(type => type.Namespace == contextType.Namespace).ToArray()),
            image);
        var functionsTypeName = configuration.Functions.Count == 0 ? null : namespaceName + "." + FunctionsTypeName;
        var contextSourceType = configuration.ContextSourceType();
        return new ScriptContextSchema(assembly, contextType, () => CreateContextFactory(contextType, contextSourceType), compilationData, functionsTypeName, loadContext);
    }

    private static Func<object, object> CreateContextFactory(Type contextType, Type contextBaseType)
    {
        var parameter = Expression.Parameter(typeof(object), "context");
        var constructor = contextType.GetConstructor([contextBaseType])!;
        var body = Expression.Convert(Expression.New(constructor, Expression.Convert(parameter, contextBaseType)), typeof(object));
        return Expression.Lambda<Func<object, object>>(body, parameter).Compile();
    }

    private static void AddRootMembersOfContext(ScriptContextSchemaTreeNode root, string contextTypeName, RootMembersAreContextMembers rootMembers, Dictionary<string, ScriptVariableDefinition> variablesByPath, Dictionary<GeneratedPropertyName, ScriptVariableDefinition> variablesByProperty)
    {
        foreach (var (name, child) in root.Children)
        {
            var isContextMember = child.Variable is not null && ScriptContextSourceWriter.IsAvailableAsContextMember(name, rootMembers);
            if (isContextMember)
            {
                variablesByProperty[new GeneratedPropertyName(contextTypeName, name)] = variablesByPath[child.Variable!.Path];
            }
        }
    }

    private static void AddGeneratedMembers(ScriptContextSchemaTreeNode node, string path, string namespaceName, Dictionary<string, ScriptVariableDefinition> variablesByPath, Dictionary<GeneratedPropertyName, ScriptVariableDefinition> variablesByProperty, Dictionary<string, string> pathsByNodeTypeName)
    {
        var nodeTypeName = namespaceName + ".Node" + node.Id;
        pathsByNodeTypeName[nodeTypeName] = path;
        foreach (var (name, child) in node.Children)
        {
            if (child.Variable is { } variable)
            {
                variablesByProperty[new GeneratedPropertyName(nodeTypeName, name)] = variablesByPath[variable.Path];
            }
            else
            {
                AddGeneratedMembers(child, path.Length == 0 ? name : path + "." + name, namespaceName, variablesByPath, variablesByProperty, pathsByNodeTypeName);
            }
        }
    }

    private static ScriptContextSchemaTreeNode BuildSchemaTree(ScriptContextDescription description)
    {
        try
        {
            return ScriptContextSourceWriter.BuildSchemaTree(description);
        }
        catch (ScriptContextSchemaConflictException conflict)
        {
            throw ScriptFoundryException.InvalidContextSchema(conflict.Path);
        }
    }

    private static ScriptContextDescription ToContextDescription(ScriptContextSchemaConfiguration configuration)
    {
        ThrowIfAnyNameOfTheContextIsInvalid(configuration);
        return new ScriptContextDescription(
            configuration.ContextBaseTypeNameAndInterfaces(),
            configuration.ContextSourceType().ToScriptTypeName(),
            configuration.Variables.Select(ToVariableDescription).ToArray(),
            configuration.HostNodes.Select(hostNode => ToHostNodeDescription(hostNode, configuration)).ToArray(),
            configuration.Functions.Select(ToFunctionDescription).ToArray(),
            ToRootMembers(configuration),
            new ScriptContextAccessorNames(configuration.ReadMethodName, configuration.WriteMethodName, configuration.ReadHostNodeMethodName, configuration.CallFunctionMethodName));
    }

    private static void ThrowIfAnyNameOfTheContextIsInvalid(ScriptContextSchemaConfiguration configuration)
    {
        var pathSegments = configuration.Variables
            .Select(variable => variable.Path)
            .Concat(configuration.HostNodes.Select(hostNode => hostNode.Path))
            .SelectMany(path => path.Split('.'))
            .Where(segment => segment != "*");
        var functionNames = configuration.Functions
            .SelectMany(function => function.Parameters.Select(parameter => parameter.Name).Append(function.Name));

        foreach (var name in pathSegments.Concat(functionNames).Concat(AccessorNamesTheContextUses(configuration)))
        {
            ScriptCompilationException.ThrowIfIdentifierIsInvalid(name);
        }
    }

    private static IEnumerable<string> AccessorNamesTheContextUses(ScriptContextSchemaConfiguration configuration)
    {
        if (configuration.Variables.Count != 0)
        {
            yield return configuration.ReadMethodName;
        }

        if (configuration.Variables.Any(variable => variable.CanWrite))
        {
            yield return configuration.WriteMethodName;
        }

        if (configuration.HostNodes.Count != 0)
        {
            yield return configuration.ReadHostNodeMethodName;
        }

        if (configuration.Functions.Count != 0)
        {
            yield return configuration.CallFunctionMethodName;
        }
    }

    private static ScriptContextVariableDescription ToVariableDescription(ScriptVariableDefinition variable)
    {
        return new ScriptContextVariableDescription(variable.Path, variable.Type.ToScriptTypeName(), variable.CanWrite, variable.Slot);
    }

    private static ScriptContextHostNodeDescription ToHostNodeDescription(ScriptHostNodeDefinition hostNode, ScriptContextSchemaConfiguration configuration)
    {
        const BindingFlags members = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var namesOfChildPaths = NamesOfTheChildPathsOf(hostNode.Path, configuration);
        var properties = hostNode.HostType
            .GetProperties(members)
            .Where(property => property.GetIndexParameters().Length == 0 && property.GetMethod?.IsPublic == true && !namesOfChildPaths.Contains(property.Name))
            .Select(ToHostPropertyDescription)
            .ToArray();
        var methods = hostNode.HostType
            .GetMethods(members)
            .Where(method => IsForwardableHostMethod(method) && !namesOfChildPaths.Contains(method.Name))
            .Select(ToHostMethodDescription)
            .ToArray();

        return new ScriptContextHostNodeDescription(hostNode.Path, hostNode.HostType.ToScriptTypeName(), properties, methods);
    }

    private static HashSet<string> NamesOfTheChildPathsOf(string path, ScriptContextSchemaConfiguration configuration)
    {
        var prefix = path + ".";
        var childNames = configuration.Variables
            .Select(variable => variable.Path)
            .Concat(configuration.HostNodes.Select(hostNode => hostNode.Path))
            .Where(childPath => childPath.StartsWith(prefix, StringComparison.Ordinal))
            .Select(childPath => childPath.Substring(prefix.Length).Split('.')[0]);

        return new HashSet<string>(childNames, StringComparer.Ordinal);
    }

    private static ScriptContextHostPropertyDescription ToHostPropertyDescription(PropertyInfo property)
    {
        ScriptCompilationException.ThrowIfIdentifierIsInvalid(property.Name);
        return new ScriptContextHostPropertyDescription(property.Name, property.PropertyType.ToScriptTypeName());
    }

    private static ScriptContextHostMethodDescription ToHostMethodDescription(MethodInfo method)
    {
        ScriptCompilationException.ThrowIfIdentifierIsInvalid(method.Name);
        var parameterTypeNames = method
            .GetParameters()
            .Select(parameter => parameter.ParameterType.ToScriptTypeName())
            .ToArray();

        return new ScriptContextHostMethodDescription(method.Name, method.ReturnType.ToScriptTypeName(), parameterTypeNames);
    }

    private static ScriptContextFunctionDescription ToFunctionDescription(ScriptContextFunctionDefinition function)
    {
        var parameters = function.Parameters
            .Select(parameter => new ScriptContextFunctionParameterDescription(parameter.Name, parameter.Type.ToScriptTypeName()))
            .ToArray();

        return new ScriptContextFunctionDescription(function.Name, parameters, function.ReturnType.ToScriptTypeName());
    }

    private static ScriptContextRootMembers ToRootMembers(ScriptContextSchemaConfiguration configuration)
    {
        if (!configuration.RootMembersAreContextMembers)
        {
            return new RootMembersStayUnderVariables();
        }

        const BindingFlags anyMember = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
        var memberNames = configuration.ContextBaseType
            .GetMembers(anyMember)
            .Select(member => member.Name)
            .Distinct()
            .ToArray();

        return new RootMembersAreContextMembers(configuration.NamesKeptOffTheContext, memberNames);
    }

    private static Type ContextSourceType(this ScriptContextSchemaConfiguration configuration)
    {
        return configuration.ContextBaseType.IsGenericTypeDefinition ? configuration.ContextBaseType.BaseType! : configuration.ContextBaseType;
    }

    private static string ContextBaseTypeNameAndInterfaces(this ScriptContextSchemaConfiguration configuration)
    {
        if (!configuration.ContextBaseType.IsGenericTypeDefinition)
        {
            return configuration.ContextBaseType.ToScriptTypeName();
        }

        return configuration.ContextBaseType.ToScriptTypeNameClosedOver("Node0") + ", " + typeof(IScriptContextVariables<>).ToScriptTypeNameClosedOver("Node0");
    }

    private static bool IsForwardableHostMethod(MethodInfo method) =>
        !method.IsSpecialName && !method.IsGenericMethod && method.GetParameters().All(parameter => !parameter.ParameterType.IsByRef && !parameter.IsOptional);
}
