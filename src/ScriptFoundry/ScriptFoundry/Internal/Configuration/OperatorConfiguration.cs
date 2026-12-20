using System.Collections.Frozen;

namespace ScriptFoundry;

internal static class OperatorConfiguration
{
    internal static FrozenSet<string> SupportedNames { get; } = new[]
    {
        "op_Implicit",
        "op_Explicit",
        "op_Addition",
        "op_Subtraction",
        "op_Multiply",
        "op_Division",
        "op_Modulus",
        "op_Equality",
        "op_Inequality",
        "op_LessThan",
        "op_LessThanOrEqual",
        "op_GreaterThan",
        "op_GreaterThanOrEqual",
        "op_BitwiseAnd",
        "op_BitwiseOr",
        "op_ExclusiveOr",
        "op_LeftShift",
        "op_RightShift",
        "op_UnaryPlus",
        "op_UnaryNegation",
        "op_LogicalNot",
        "op_OnesComplement",
        "op_Increment",
        "op_Decrement"
    }.ToFrozenSet(StringComparer.Ordinal);
}
