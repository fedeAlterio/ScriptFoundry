using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace ScriptFoundry;

internal static class CallbackRestrictionHelpers
{
    public static ScriptCallbackRestrictionAttribute? FindCallbackRestriction(this IParameterSymbol parameter)
    {
        var attribute = parameter.ThisParameterAndTheOnesItOverridesOrImplements()
            .SelectMany(candidate => candidate.GetAttributes())
            .FirstOrDefault(IsACallbackRestriction);
        if (attribute == null)
        {
            return null;
        }

        return new ScriptCallbackRestrictionAttribute
        {
            CapturesOnlyScriptParametersAndContext = attribute.IsNamedFlagSet(nameof(ScriptCallbackRestrictionAttribute.CapturesOnlyScriptParametersAndContext)),
            ForbidsAwaitAndWrites = attribute.IsNamedFlagSet(nameof(ScriptCallbackRestrictionAttribute.ForbidsAwaitAndWrites))
        };
    }

    public static bool IsDeclaredInside(this ISymbol symbol, IAnonymousFunctionOperation lambda)
    {
        var span = lambda.Syntax.Span;
        var tree = lambda.Syntax.SyntaxTree;

        return symbol.Locations.Any(location => location.IsInSource && location.SourceTree == tree && span.Contains(location.SourceSpan));
    }

    public static bool IsAScriptParameter(this IParameterSymbol parameter)
    {
        return parameter.ContainingSymbol is IMethodSymbol { MethodKind: not (MethodKind.AnonymousFunction or MethodKind.LocalFunction) };
    }

    public static IOperation? WriteTarget(this IOperation operation)
    {
        return operation switch
        {
            ISimpleAssignmentOperation { Parent: IObjectOrCollectionInitializerOperation } => null,
            IAssignmentOperation assignment => assignment.Target,
            IIncrementOrDecrementOperation increment => increment.Target,
            _ => null
        };
    }

    public static bool IsALocalDeclaredInside(this IOperation target, IAnonymousFunctionOperation lambda)
    {
        return target is ILocalReferenceOperation local && local.Local.IsDeclaredInside(lambda);
    }

    public static bool IsReservedForGeneratedCode(this ISymbol symbol)
    {
        return symbol.Name.StartsWith(CompilerConfiguration.ReservedIdentifierPrefix, StringComparison.Ordinal);
    }

    public static bool IsALocalReservedForGeneratedCode(this IOperation target)
    {
        return target is ILocalReferenceOperation local && local.Local.IsReservedForGeneratedCode();
    }

    public static bool ProducesAnAwaitable(this IOperation operation)
    {
        return operation is IInvocationOperation or IPropertyReferenceOperation && operation.Type is INamedTypeSymbol { Name: "Task" or "ValueTask", ContainingNamespace: { Name: "Tasks", ContainingNamespace: { Name: "Threading", ContainingNamespace.Name: "System" } } };
    }

    public static bool IsAssignedAnywhereInTheScript(this IAnonymousFunctionOperation lambda, IParameterSymbol parameter)
    {
        IOperation root = lambda;
        while (root.Parent != null)
        {
            root = root.Parent;
        }

        return root
            .DescendantsAndSelf()
            .Any(operation => operation.WriteTarget() is IParameterReferenceOperation written && SymbolEqualityComparer.Default.Equals(written.Parameter, parameter));
    }

    private static IEnumerable<IParameterSymbol> ThisParameterAndTheOnesItOverridesOrImplements(this IParameterSymbol parameter)
    {
        yield return parameter;
        if (parameter.ContainingSymbol is not IMethodSymbol method)
        {
            yield break;
        }

        for (var overridden = method.OverriddenMethod; overridden != null; overridden = overridden.OverriddenMethod)
        {
            yield return overridden.Parameters[parameter.Ordinal];
        }

        foreach (var interfaceMethod in method.ImplementedInterfaceMethods())
        {
            yield return interfaceMethod.Parameters[parameter.Ordinal];
        }
    }

    private static IEnumerable<IMethodSymbol> ImplementedInterfaceMethods(this IMethodSymbol method)
    {
        return method.ContainingType.AllInterfaces
            .SelectMany(contract => contract.GetMembers().OfType<IMethodSymbol>())
            .Where(member => SymbolEqualityComparer.Default.Equals(method.ContainingType.FindImplementationForInterfaceMember(member), method))
            .Concat(method.ExplicitInterfaceImplementations);
    }

    private static bool IsACallbackRestriction(AttributeData attribute)
    {
        return attribute.AttributeClass?.ToDisplayString() == typeof(ScriptCallbackRestrictionAttribute).FullName;
    }

    private static bool IsNamedFlagSet(this AttributeData attribute, string name)
    {
        return attribute.NamedArguments.Any(argument => argument.Key == name && argument.Value.Value is true);
    }
}
