using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis;

namespace ScriptFoundry;

internal sealed class OperationValidator
{
    private readonly SymbolResolver _resolver;
    private readonly ITypeRegistry _types;
    private readonly IMethodRegistry _methods;
    private readonly IPropertyRegistry _properties;
    private readonly Type? _receiverTypeInScope;

    public OperationValidator(SymbolResolver resolver, ITypeRegistry types, IMethodRegistry methods, IPropertyRegistry properties, Type? receiverTypeInScope)
    {
        _resolver = resolver;
        _types = types;
        _methods = methods;
        _properties = properties;
        _receiverTypeInScope = receiverTypeInScope;
    }

    // Inspect implicit operations too: syntax alone misses conversion and operator calls.
    public void ValidateOperationTree(IOperation operation)
    {
        ValidateOperationType(operation);
        ValidateOperation(operation);

        foreach (var child in operation.ChildOperations)
        {
            ValidateOperationTree(child);
        }
    }

    private void ValidateOperationType(IOperation operation)
    {
        if (operation is IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } && _receiverTypeInScope != null)
        {
            ScriptCompilationException.ThrowIfTypeIsNotAllowed(_types, _receiverTypeInScope);
            return;
        }

        if (operation.Type != null && !operation.IsImplicitBoxingOfSafeTextIntoAString())
        {
            _resolver.ResolveAllowedType(operation.Type, _types);
        }
    }

    private void ValidateOperation(IOperation operation)
    {
        switch (operation)
        {
            case IBlockOperation or IVariableDeclarationGroupOperation or IVariableDeclarationOperation or IVariableDeclaratorOperation or IVariableInitializerOperation or ILocalReferenceOperation or IParameterReferenceOperation or ILiteralOperation or IConditionalOperation or IReturnOperation or IExpressionStatementOperation or IInstanceReferenceOperation:
            case IConversionOperation conversion when conversion.IsStandardConversion():
            case IUnaryOperation unary when unary.OperatorMethod == null:
            case IIncrementOrDecrementOperation increment when increment.OperatorMethod == null:
            case ISimpleAssignmentOperation:
            case IArgumentOperation argument when argument.IsExplicitStandardArgument():
            case IArgumentOperation { ArgumentKind: ArgumentKind.DefaultValue }:
            case IDefaultValueOperation:
            case ICoalesceOperation coalesce when !coalesce.ValueConversion.IsUserDefined:
            case IForLoopOperation:
            case IWhileLoopOperation { ConditionIsTop: true, ConditionIsUntil: false }:
            case IBranchOperation { BranchKind: BranchKind.Break or BranchKind.Continue }:
            case ISwitchOperation or ISwitchCaseOperation or IDefaultCaseClauseOperation or ISingleValueCaseClauseOperation or IPatternCaseClauseOperation:
            case ISwitchExpressionOperation or ISwitchExpressionArmOperation or IIsPatternOperation or IPropertySubpatternOperation:
                break;
            case IIsTypeOperation isType:
                _resolver.ResolveAllowedType(isType.TypeOperand, _types);
                break;
            case IConstantPatternOperation or IRelationalPatternOperation or ITypePatternOperation or IDeclarationPatternOperation or IDiscardPatternOperation or INegatedPatternOperation or IBinaryPatternOperation:
                ValidatePatternTypes((IPatternOperation)operation);
                break;
            case IRecursivePatternOperation { DeconstructionSubpatterns.Length: 0, DeclaredSymbol: null, DeconstructSymbol: null } recursive:
                ValidatePatternTypes(recursive);
                break;
            case ILocalFunctionOperation localFunction:
                ValidateLocalFunctionSignature(localFunction.Symbol);
                break;
            case IInvocationOperation invocation when invocation.TargetMethod.MethodKind == MethodKind.LocalFunction:
                ValidateLocalFunctionSignature(invocation.TargetMethod);
                ScriptCompilationException.ThrowIfArgumentsAreOutOfParameterOrder(invocation.Arguments);
                break;
            case IBinaryOperation binary when binary.OperatorMethod == null:
                ScriptCompilationException.ThrowIfConcatenationIsUnsafe(binary);
                break;
            case ICompoundAssignmentOperation assignment when assignment.IsStandardAssignment():
                ScriptCompilationException.ThrowIfConcatenationIsUnsafe(assignment);
                break;
            case IBinaryOperation binary when binary.OperatorMethod != null:
                var invokesConditionalOperators = binary.OperatorKind is BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr;
                if (invokesConditionalOperators)
                {
                    throw ScriptFoundryException.UnsupportedOperator("conditional user-defined");
                }

                ValidateOperator(binary.OperatorMethod);
                break;
            case IUnaryOperation unary when unary.OperatorMethod != null:
                ValidateOperator(unary.OperatorMethod);
                break;
            case IIncrementOrDecrementOperation increment when increment.OperatorMethod != null:
                ValidateOperator(increment.OperatorMethod);
                break;
            case ICompoundAssignmentOperation assignment when assignment.OperatorMethod != null && !assignment.InConversion.IsUserDefined && !assignment.OutConversion.IsUserDefined:
                ValidateOperator(assignment.OperatorMethod);
                break;
            case IConversionOperation conversion when conversion.OperatorMethod != null:
                ValidateOperator(conversion.OperatorMethod);
                break;
            case IArgumentOperation argument when argument.ArgumentKind == ArgumentKind.Explicit:
                ValidateConversion(argument.InConversion);
                ValidateConversion(argument.OutConversion);
                break;
            case IInterpolatedStringOperation or IInterpolatedStringTextOperation:
                break;
            case IObjectOrCollectionInitializerOperation { Parent: IObjectCreationOperation }:
                break;
            case ICollectionExpressionOperation collection:
                ValidateCollectionExpression(collection);
                break;
            case IInterpolationOperation interpolation:
                ScriptCompilationException.ThrowIfInterpolatedValueIsUnsafe(interpolation);
                break;
            case IDelegateCreationOperation { Target: IAnonymousFunctionOperation }:
                break;
            case IAnonymousFunctionOperation lambda:
                ValidateCallback(lambda);
                break;
            case IFieldReferenceOperation field when field.Field.IsConst:
                _resolver.ResolveAllowedType(field.Field.ContainingType, _types);
                break;
            case IInvocationOperation invocation:
                ValidateInvocation(invocation);
                break;
            case IObjectCreationOperation creation:
                ValidateConstructor(creation);
                break;
            case IPropertyReferenceOperation property:
                ValidateProperty(property);
                break;
            case IAwaitOperation awaited:
                ValidateAwait(awaited);
                break;
            default:
                throw ScriptFoundryException.UnsupportedOperation(operation.Kind);
        }
    }

    private void ValidatePatternTypes(IPatternOperation pattern)
    {
        _resolver.ResolveAllowedType(pattern.InputType, _types);
        _resolver.ResolveAllowedType(pattern.NarrowedType, _types);
    }

    private void ValidateLocalFunctionSignature(IMethodSymbol function)
    {
        var hasUnsupportedParameters = function.Parameters.Any(parameter => parameter.RefKind != RefKind.None || parameter.IsParams || parameter.HasExplicitDefaultValue);
        var isUnsupported = function.IsGenericMethod || hasUnsupportedParameters;
        if (isUnsupported)
        {
            throw ScriptFoundryException.UnsupportedLocalFunction(function.Name);
        }

        var returnType = _resolver.ResolveAllowedType(function.ReturnType, _types);
        var returnsAnUnsupportedAwaitable = function.IsAsync && !returnType.IsSupportedAwaitable();
        if (returnsAnUnsupportedAwaitable)
        {
            throw ScriptFoundryException.UnsupportedAwaitable();
        }

        foreach (var parameter in function.Parameters)
        {
            _resolver.ResolveAllowedType(parameter.Type, _types);
        }
    }

    private void ValidateConversion(CommonConversion conversion)
    {
        if (conversion.MethodSymbol != null)
        {
            ValidateOperator(conversion.MethodSymbol);
        }
    }

    private void ValidateCallback(IAnonymousFunctionOperation lambda)
    {
        IOperation? parent = lambda.Parent;
        if (parent is IDelegateCreationOperation)
        {
            parent = parent.Parent;
        }

        while (parent is IConversionOperation conversion && conversion.IsStandardConversion())
        {
            parent = parent.Parent;
        }

        if (parent is not IArgumentOperation argument)
        {
            throw ScriptFoundryException.UnsupportedExpression(lambda.Kind);
        }

        ValidateCallbackRestriction(lambda, argument.Parameter);

        foreach (var parameter in lambda.Symbol.Parameters)
        {
            _resolver.ResolveAllowedType(parameter.Type, _types);
        }

        var returnsAnUnsupportedAwaitable = lambda.Symbol.IsAsync && !_resolver.ResolveAllowedType(lambda.Symbol.ReturnType, _types).IsSupportedAwaitable();
        if (returnsAnUnsupportedAwaitable)
        {
            throw ScriptFoundryException.UnsupportedAwaitable();
        }
    }

    private static void ValidateCallbackRestriction(IAnonymousFunctionOperation lambda, IParameterSymbol? parameter)
    {
        var restriction = parameter?.FindCallbackRestriction();
        if (restriction == null)
        {
            return;
        }

        var operationsInTheCallback = lambda.Body
            .DescendantsAndSelf()
            .ToArray();

        if (restriction.CapturesOnlyScriptParametersAndContext)
        {
            ThrowIfTheCallbackUsesLocalsDeclaredOutsideIt(lambda, operationsInTheCallback);
        }

        if (restriction.ForbidsAwaitAndWrites)
        {
            ThrowIfTheCallbackAwaitsOrWritesOutsideItsLocals(lambda, operationsInTheCallback);
        }
    }

    private static void ThrowIfTheCallbackUsesLocalsDeclaredOutsideIt(IAnonymousFunctionOperation lambda, IReadOnlyList<IOperation> operations)
    {
        foreach (var operation in operations)
        {
            ISymbol? outerSymbol = operation switch
            {
                ILocalReferenceOperation local when !local.Local.IsDeclaredInside(lambda) && !local.Local.IsReservedForGeneratedCode() => local.Local,
                IParameterReferenceOperation parameter when !parameter.Parameter.IsDeclaredInside(lambda) && !parameter.Parameter.IsAScriptParameter() && !parameter.Parameter.IsReservedForGeneratedCode() => parameter.Parameter,
                IInvocationOperation { TargetMethod.MethodKind: MethodKind.LocalFunction } call when !call.TargetMethod.IsDeclaredInside(lambda) => call.TargetMethod,
                _ => null
            };
            if (outerSymbol != null)
            {
                throw ScriptFoundryException.CallbackCapturesOuterLocal(outerSymbol.Name);
            }

            var reassignedScriptParameter = operation is IParameterReferenceOperation { Parameter: var used } && used.IsAScriptParameter() && lambda.IsAssignedAnywhereInTheScript(used);
            if (reassignedScriptParameter)
            {
                throw ScriptFoundryException.CallbackCapturesReassignedParameter(((IParameterReferenceOperation)operation).Parameter.Name);
            }
        }
    }

    private static void ThrowIfTheCallbackAwaitsOrWritesOutsideItsLocals(IAnonymousFunctionOperation lambda, IReadOnlyList<IOperation> operations)
    {
        var writesOutsideItsLocals = operations.Any(operation => operation.WriteTarget() is { } target && !target.IsALocalDeclaredInside(lambda) && !target.IsALocalReservedForGeneratedCode());
        var callsALocalFunctionDeclaredOutsideIt = operations.Any(operation => operation is IInvocationOperation { TargetMethod.MethodKind: MethodKind.LocalFunction } call && !call.TargetMethod.IsDeclaredInside(lambda));
        var awaits = lambda.Symbol.IsAsync || operations.Any(operation => operation is IAwaitOperation || operation.ProducesAnAwaitable());
        if (writesOutsideItsLocals || callsALocalFunctionDeclaredOutsideIt || awaits)
        {
            throw ScriptFoundryException.CallbackAwaitsOrWrites();
        }
    }

    private void ValidateOperator(IMethodSymbol symbol)
    {
        var method = _resolver.ResolveMethod(symbol);
        var isAllowed = method.IsSupportedOperator() && method.CanRegisterForScripts() && _types.AllowsMethod(_methods, method, null);
        if (!isAllowed)
        {
            throw ScriptFoundryException.MethodNotRegistered(method);
        }

        _resolver.ResolveAllowedType(symbol.ContainingType, _types);
        _resolver.ResolveAllowedType(symbol.ReturnType, _types);
        foreach (var parameter in symbol.Parameters)
        {
            _resolver.ResolveAllowedType(parameter.Type, _types);
        }
    }

    private void ValidateInvocation(IInvocationOperation invocation)
    {
        ScriptCompilationException.ThrowIfArgumentsAreOutOfParameterOrder(invocation.Arguments);
        var method = _resolver.ResolveMethod(invocation.TargetMethod);
        var targetType = ReceiverTypeOf(invocation.Instance);
        var isForbidden = !_types.AllowsMethod(_methods, method, targetType) || method.Name == nameof(GetType);
        if (isForbidden)
        {
            throw ScriptFoundryException.MethodNotRegistered(method);
        }

        _resolver.ResolveAllowedType(invocation.TargetMethod.ContainingType, _types);
        foreach (var argument in invocation.TargetMethod.TypeArguments)
        {
            _resolver.ResolveAllowedType(argument, _types);
        }


        foreach (var parameter in invocation.TargetMethod.Parameters)
        {
            _resolver.ResolveAllowedType(parameter.Type, _types);
        }
    }

    private void ValidateProperty(IPropertyReferenceOperation property)
    {
        ScriptCompilationException.ThrowIfArgumentsAreOutOfParameterOrder(property.Arguments);
        var info = _resolver.ResolveProperty(property.Property);
        _resolver.ResolveAllowedType(property.Property.ContainingType, _types);
        var targetType = ReceiverTypeOf(property.Instance);
        if (property.IsAssignedByAnObjectInitializer())
        {
            ValidatePropertyInitialization(info, targetType);
            return;
        }

        var (read, write) = property.GetRequiredAccess();
        var cannotRead = read && !_types.AllowsProperty(_properties, info, false, targetType);
        var cannotWrite = write && !_types.AllowsProperty(_properties, info, true, targetType);
        var isForbidden = cannotRead || cannotWrite;
        if (isForbidden)
        {
            throw ScriptFoundryException.PropertyNotRegistered(info);
        }
    }

    private void ValidateCollectionExpression(ICollectionExpressionOperation collection)
    {
        var isAReadOnlySequence = collection.ConstructMethod == null && collection.Type is INamedTypeSymbol { TypeKind: TypeKind.Interface } target && target.IsAReadOnlySequenceInterface();
        var hasSpreads = collection.Elements.Any(element => element is ISpreadOperation);
        if (!isAReadOnlySequence || hasSpreads)
        {
            throw ScriptFoundryException.UnsupportedCollectionExpression(collection.Type == null ? null : _resolver.ResolveType(collection.Type));
        }
    }

    private void ValidatePropertyInitialization(System.Reflection.PropertyInfo property, Type? createdType)
    {
        var isAllowed = createdType != null && property.GetIndexParameters().Length == 0 && _types.AllowsPropertyInitialization(_properties, property, createdType);
        if (!isAllowed)
        {
            throw ScriptFoundryException.PropertyNotRegistered(property);
        }
    }

    private Type? ReceiverTypeOf(IOperation? instance)
    {
        return instance switch
        {
            IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance } when _receiverTypeInScope != null => _receiverTypeInScope,
            { Type: { } receiver } => _resolver.ResolveType(receiver),
            _ => null
        };
    }

    private void ValidateConstructor(IObjectCreationOperation creation)
    {
        var hasUnsupportedInitializers = creation.Initializer != null && creation.Initializer.Initializers.Any(initializer => initializer.AsPropertyAssignmentOfTheCreatedObject() == null);
        if (hasUnsupportedInitializers)
        {
            throw ScriptFoundryException.UnsupportedObjectInitializer();
        }

        ScriptCompilationException.ThrowIfArgumentsAreOutOfParameterOrder(creation.Arguments);
        var symbol = creation.Constructor ?? throw ScriptFoundryException.UnsupportedConstructor(creation.Type);
        var constructor = _resolver.ResolveConstructor(symbol);
        var isAllowed = constructor.CanRegisterForScripts() && _types.IsConstructorAllowed(constructor);
        if (!isAllowed)
        {
            throw ScriptFoundryException.ConstructorNotAllowed(constructor);
        }

        _resolver.ResolveAllowedType(symbol.ContainingType, _types);
        foreach (var parameter in symbol.Parameters)
        {
            _resolver.ResolveAllowedType(parameter.Type, _types);
        }
    }

    private void ValidateAwait(IAwaitOperation awaited)
    {
        var type = _resolver.ResolveAllowedType(awaited.Operation.Type!, _types);
        var isSupported = type.IsSupportedAwaitable();
        if (!isSupported)
        {
            throw ScriptFoundryException.UnsupportedAwaitable();
        }
    }
}
