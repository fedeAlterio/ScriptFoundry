using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis;

namespace ScriptFoundry;

internal static class OperationHelpers
{
    public static bool IsStandardConversion(this IConversionOperation conversion)
    {
        return conversion.OperatorMethod == null && !conversion.Conversion.IsUserDefined;
    }

    public static bool IsStandardAssignment(this ICompoundAssignmentOperation assignment)
    {
        return assignment.OperatorMethod == null && !assignment.InConversion.IsUserDefined && !assignment.OutConversion.IsUserDefined;
    }

    public static IPropertySymbol? AsPropertyAssignmentOfTheCreatedObject(this IOperation initializer)
    {
        var isPropertyAssignmentOfTheCreatedObject = initializer is ISimpleAssignmentOperation
        {
            Target: IPropertyReferenceOperation
            {
                Instance: IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ImplicitReceiver },
                Arguments.Length: 0
            }
        };

        return isPropertyAssignmentOfTheCreatedObject ? ((IPropertyReferenceOperation)((ISimpleAssignmentOperation)initializer).Target).Property : null;
    }

    public static bool ReturnsAValuelessAwaitable(this IMethodSymbol lambda)
    {
        return lambda.IsAsync && lambda.ReturnType is INamedTypeSymbol { IsGenericType: false, Name: "Task" or "ValueTask" } awaitable && awaitable.ContainingNamespace.ToDisplayString() == "System.Threading.Tasks";
    }

    public static bool IsAReadOnlySequenceInterface(this INamedTypeSymbol type)
    {
        var definition = type.OriginalDefinition.ToDisplayString();

        return definition is "System.Collections.Generic.IEnumerable<T>" or "System.Collections.Generic.IReadOnlyCollection<T>" or "System.Collections.Generic.IReadOnlyList<T>";
    }

    public static bool IsAssignedByAnObjectInitializer(this IPropertyReferenceOperation property)
    {
        return property.Parent is ISimpleAssignmentOperation { Parent: IObjectOrCollectionInitializerOperation } assignment && assignment.Target == property;
    }

    public static bool IsExplicitStandardArgument(this IArgumentOperation argument)
    {
        return argument.ArgumentKind == ArgumentKind.Explicit && !argument.InConversion.IsUserDefined && !argument.OutConversion.IsUserDefined;
    }

    public static bool HasSafeTextForm(this IOperation value)
    {
        var valueBeforeImplicitConversion = value is IConversionOperation { IsImplicit: true } conversion && conversion.IsStandardConversion() ? conversion.Operand : value;
        return valueBeforeImplicitConversion.Type?.SpecialType is SpecialType.System_String or SpecialType.System_Boolean or SpecialType.System_Char
            or SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_UInt16
            or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64
            or SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal;
    }

    public static bool IsImplicitBoxingOfSafeTextIntoAString(this IOperation operation)
    {
        var isImplicitBoxingOfSafeText = operation is IConversionOperation { IsImplicit: true, Type.SpecialType: SpecialType.System_Object } conversion
            && conversion.IsStandardConversion()
            && conversion.Operand.HasSafeTextForm();
        var buildsAString = operation.Parent switch
        {
            IBinaryOperation binary => binary.OperatorKind == BinaryOperatorKind.Add && binary.Type?.SpecialType == SpecialType.System_String,
            ICompoundAssignmentOperation assignment => assignment.Type?.SpecialType == SpecialType.System_String,
            IInterpolationOperation => true,
            _ => false
        };

        return isImplicitBoxingOfSafeText && buildsAString;
    }

    public static (bool Read, bool Write) GetRequiredAccess(this IPropertyReferenceOperation property)
    {
        var parent = property.Parent;
        var isAssignmentTarget = parent is IAssignmentOperation assignment && assignment.Target == property;
        var isIncrement = parent is IIncrementOrDecrementOperation;
        var write = isAssignmentTarget || isIncrement;
        var read = !write || parent is ICompoundAssignmentOperation || isIncrement;

        return (read, write);
    }
}
