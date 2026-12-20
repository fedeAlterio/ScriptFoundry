using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace ScriptFoundry;

public sealed partial class ScriptCompilationException
{
    internal static void ThrowIfArgumentsAreOutOfParameterOrder(IEnumerable<IArgumentOperation> arguments)
    {
        var ordinalsInWrittenOrder = arguments
            .Where(argument => argument.ArgumentKind == ArgumentKind.Explicit && argument.Parameter != null)
            .OrderBy(argument => argument.Syntax.SpanStart)
            .Select(argument => argument.Parameter!.Ordinal)
            .ToArray();

        var isInParameterOrder = ordinalsInWrittenOrder
            .Zip(ordinalsInWrittenOrder.Skip(1))
            .All(pair => pair.First < pair.Second);

        if (!isInParameterOrder)
        {
            throw ScriptFoundryException.NamedArgumentsOutOfParameterOrder();
        }
    }

    internal static void ThrowIfIdentifierIsInvalid(string name)
    {
        var escapedName = "@" + name;
        var token = SyntaxFactory.ParseToken(escapedName);
        var isInvalid = string.IsNullOrEmpty(name) || token.ContainsDiagnostics || token.ValueText != name || token.ToFullString() != escapedName;
        if (isInvalid)
        {
            throw ScriptFoundryException.InvalidIdentifier(name);
        }
    }

    internal static void ThrowIfSourceIsTooLong(string source, int maximumLength)
    {
        if (source.Length > maximumLength)
        {
            throw ScriptFoundryException.SourceTooLong();
        }
    }

    internal static void ThrowIfGeneratedSourceIsTooLong(string source, SafeCompilerOptions options)
    {
        var maximumLength = options.MaxSourceLength * (long)CompilerConfiguration.GeneratedSourceExpansionFactor;

        if (source.Length > maximumLength)
        {
            throw ScriptFoundryException.GeneratedSourceTooLong();
        }
    }

    internal static void ThrowIfTypeIsNotAllowed(ITypeRegistry registry, Type type, string role = "Type")
    {
        var isForbidden = type.IsForbiddenForScripts() || !registry.IsAllowed(type);
        if (isForbidden)
        {
            throw ScriptFoundryException.TypeNotRegistered(type, role);
        }
    }

    internal static void ThrowIfMethodCallIsNotAllowed(MethodCallNode call, IMethodRegistry methods, ITypeRegistry types)
    {
        var method = call.Method;
        var targetType = call.Target?.GetExpressionType();
        var hasRegisteredSignature = types.AllowsMethod(methods, method, targetType) && !method.ContainsGenericParameters && !method.IsSpecialName && method.Name != nameof(GetType);
        var matchesCall = method.ReturnType == call.ReturnType && method.GetParameters().Length == call.Arguments.Count && method.IsStatic == (call.Target is null);
        var isAllowed = hasRegisteredSignature && !method.HasUnsupportedParameters() && method.DeclaringType != null && matchesCall;
        if (!isAllowed)
        {
            throw ScriptFoundryException.MethodNotAllowed(method);
        }
    }

    internal static void ThrowIfPropertyAccessIsNotAllowed(PropertyAccessNode node, IPropertyRegistry properties, ITypeRegistry types, bool read, bool write)
    {
        var property = node.Property;
        var accessor = write ? property.SetMethod : property.GetMethod;
        var targetType = node.Target?.GetExpressionType();
        var hasReadPermission = !read || types.AllowsProperty(properties, property, false, targetType);
        var hasWritePermission = !write || types.AllowsProperty(properties, property, true, targetType);
        var hasValidReceiver = accessor != null && accessor.IsStatic == (node.Target == null);
        var isAllowed = hasReadPermission && hasWritePermission && hasValidReceiver && property.GetIndexParameters().Length == 0;
        if (!isAllowed)
        {
            throw ScriptFoundryException.PropertyNotAllowed(property);
        }
    }

    internal static void ThrowIfPropertySubpatternIsNotAllowed(PropertySubpatternNode subpattern, Type matchedType, IPropertyRegistry properties, ITypeRegistry types)
    {
        var property = subpattern.Property;
        var hasReadPermission = types.AllowsProperty(properties, property, false, matchedType) && property.CanRegisterForScripts(true, false);
        var belongsToTheMatchedType = property.DeclaringType != null && property.DeclaringType.IsAssignableFrom(matchedType);
        var isAnInstanceProperty = property.GetMethod is { IsStatic: false } && property.GetIndexParameters().Length == 0;
        var isAllowed = hasReadPermission && belongsToTheMatchedType && isAnInstanceProperty;
        if (!isAllowed)
        {
            throw ScriptFoundryException.PropertyNotAllowed(property);
        }

        ThrowIfTypeIsNotAllowed(types, property.PropertyType);
        ThrowIfTypeIsNotAllowed(types, property.DeclaringType!);
    }

    internal static void ThrowIfCollectionTypeIsNotAllowed(ITypeRegistry types, Type collectionType)
    {
        ThrowIfTypeIsNotAllowed(types, collectionType);
        var definition = collectionType.IsGenericType ? collectionType.GetGenericTypeDefinition() : null;
        var isAReadOnlySequence = definition == typeof(IEnumerable<>) || definition == typeof(IReadOnlyCollection<>) || definition == typeof(IReadOnlyList<>);
        if (!isAReadOnlySequence)
        {
            throw ScriptFoundryException.UnsupportedCollectionExpression(collectionType);
        }
    }

    internal static void ThrowIfPropertyInitializationIsNotAllowed(PropertyInitializerNode initializer, Type createdType, IPropertyRegistry properties, ITypeRegistry types)
    {
        var property = initializer.Property;
        var belongsToTheCreatedType = property.DeclaringType != null && property.DeclaringType.IsAssignableFrom(createdType);
        var isAllowed = belongsToTheCreatedType && property.GetIndexParameters().Length == 0 && types.AllowsPropertyInitialization(properties, property, createdType);
        if (!isAllowed)
        {
            throw ScriptFoundryException.PropertyNotAllowed(property);
        }
    }

    internal static void ThrowIfConcatenationIsUnsafe(IBinaryOperation binary)
    {
        var isStringAddition = binary.OperatorKind == BinaryOperatorKind.Add && binary.Type?.SpecialType == SpecialType.System_String;
        var hasOperandWithoutSafeTextForm = !binary.LeftOperand.HasSafeTextForm() || !binary.RightOperand.HasSafeTextForm();
        var invokesUnsafeImplicitConversion = isStringAddition && hasOperandWithoutSafeTextForm;
        if (invokesUnsafeImplicitConversion)
        {
            throw ScriptFoundryException.ImplicitStringConversion();
        }
    }

    internal static void ThrowIfConcatenationIsUnsafe(ICompoundAssignmentOperation assignment)
    {
        var isStringAssignment = assignment.Type?.SpecialType == SpecialType.System_String;
        var invokesUnsafeImplicitConversion = isStringAssignment && !assignment.Value.HasSafeTextForm();
        if (invokesUnsafeImplicitConversion)
        {
            throw ScriptFoundryException.ImplicitStringConversion();
        }
    }

    internal static void ThrowIfInterpolatedValueIsUnsafe(IInterpolationOperation interpolation)
    {
        if (!interpolation.Expression.HasSafeTextForm())
        {
            throw ScriptFoundryException.ImplicitStringConversion();
        }
    }

    internal static void ThrowIfCompilationFailed(CompilationDiagnostics diagnostics)
    {
        if (diagnostics.HasErrors)
        {
            throw ScriptFoundryException.CompilationFailed(diagnostics);
        }
    }

    internal static void ThrowIfArgumentsAreUnsupported(InvocationExpressionSyntax invocation)
    {
        var hasUnsupportedArguments = invocation.ArgumentList.Arguments.Any(argument => argument.RefKindKeyword != default);
        if (hasUnsupportedArguments)
        {
            throw ScriptFoundryException.UnsupportedArguments();
        }
    }

    internal static void ThrowIfLocalFunctionIsUnsupported(LocalFunctionStatementSyntax function, IMethodSymbol symbol)
    {
        var hasUnsupportedModifiers = function.Modifiers.Any(modifier => !modifier.IsKind(SyntaxKind.StaticKeyword) && !modifier.IsKind(SyntaxKind.AsyncKeyword));
        var isGenericOrAnnotated = symbol.IsGenericMethod || function.AttributeLists.Count > 0;
        var hasUnsupportedParameters = symbol.Parameters.Any(parameter => parameter.RefKind != RefKind.None || parameter.IsParams || parameter.HasExplicitDefaultValue);
        var isUnsupported = hasUnsupportedModifiers || isGenericOrAnnotated || hasUnsupportedParameters;
        if (isUnsupported)
        {
            throw ScriptFoundryException.UnsupportedLocalFunction(symbol.Name);
        }
    }

    internal static void ThrowIfForLoopIsUnsupported(ForStatementSyntax loop)
    {
        var declaresSeveralVariables = loop.Declaration is { Variables.Count: > 1 };
        var hasExpressionInitializers = loop.Initializers.Count > 0;
        if (declaresSeveralVariables || hasExpressionInitializers)
        {
            throw ScriptFoundryException.UnsupportedForLoop();
        }
    }

    internal static void ThrowIfParametersAreNotAllowed(ScriptParameter[] parameters, ITypeRegistry types)
    {
        foreach (var parameter in parameters)
        {
            _ = new ScriptIdentifier(parameter.Name);
            ScriptCompilationException.ThrowIfTypeIsNotAllowed(types, parameter.Type, "Parameter type");
        }
    }

    internal static void ThrowIfSyntaxIsUnsafe(CompilationUnitSyntax root, SafeCompilerOptions options)
    {
        var hasDirectives = root.DescendantTrivia(descendIntoTrivia: true).Any(trivia => trivia.IsDirective);
        if (hasDirectives)
        {
            throw ScriptFoundryException.PreprocessorDirective();
        }

        ScriptCompilationException.ThrowIfSyntaxIsTooComplex(root, options);
    }

    private static void ThrowIfSyntaxIsTooComplex(SyntaxNode root, SafeCompilerOptions options)
    {
        var maximumNodes = options.MaxAstNodes * (long)CompilerConfiguration.SyntaxNodeExpansionFactor;
        var maximumDepth = options.MaxAstDepth + CompilerConfiguration.WrapperSyntaxDepth;
        var pending = new Stack<(SyntaxNode Node, int Depth)>();
        pending.Push((root, 0));
        var count = 0;

        while (pending.TryPop(out var next))
        {
            var exceedsLimits = ++count > maximumNodes || next.Depth > maximumDepth;
            if (exceedsLimits)
            {
                throw ScriptFoundryException.SyntaxTooComplex();
            }

            foreach (var child in next.Node.ChildNodes())
            {
                pending.Push((child, next.Depth + 1));
            }
        }
    }
}
