using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Operations;

namespace ScriptFoundry;

internal static class OperatorHelpers
{
    public static string ApplyToOperand(this UnaryOperator op, string operand)
    {
        return op switch
        {
            UnaryOperator.PostIncrement => operand + "++",
            UnaryOperator.PostDecrement => operand + "--",
            UnaryOperator.PreIncrement => "++" + operand,
            UnaryOperator.PreDecrement => "--" + operand,
            UnaryOperator.Plus => "(+" + operand + ")",
            UnaryOperator.Minus => "(-" + operand + ")",
            UnaryOperator.Not => "(!" + operand + ")",
            UnaryOperator.BitNot => "(~" + operand + ")",
            _ => throw ScriptFoundryException.UnsupportedOperator("unary")
        };
    }

    public static string ToSourceOperator(this AssignmentOperator op)
    {
        return op switch
        {
            AssignmentOperator.Assign => "=",
            AssignmentOperator.Add => "+=",
            AssignmentOperator.Subtract => "-=",
            AssignmentOperator.Multiply => "*=",
            AssignmentOperator.Divide => "/=",
            AssignmentOperator.Modulo => "%=",
            _ => throw ScriptFoundryException.UnsupportedOperator("assignment")
        };
    }

    public static string ToSourceOperator(this BinaryOperator op)
    {
        return op switch
        {
            BinaryOperator.Add => "+",
            BinaryOperator.Subtract => "-",
            BinaryOperator.Multiply => "*",
            BinaryOperator.Divide => "/",
            BinaryOperator.Modulo => "%",
            BinaryOperator.Equal => "==",
            BinaryOperator.NotEqual => "!=",
            BinaryOperator.Less => "<",
            BinaryOperator.LessOrEqual => "<=",
            BinaryOperator.Greater => ">",
            BinaryOperator.GreaterOrEqual => ">=",
            BinaryOperator.And => "&&",
            BinaryOperator.Or => "||",
            BinaryOperator.BitAnd => "&",
            BinaryOperator.BitOr => "|",
            BinaryOperator.Xor => "^",
            BinaryOperator.LeftShift => "<<",
            BinaryOperator.RightShift => ">>",
            BinaryOperator.Coalesce => "??",
            _ => throw ScriptFoundryException.UnsupportedOperator("binary")
        };
    }

    public static string ToSourceOperator(this RelationalPatternOperator op)
    {
        return op switch
        {
            RelationalPatternOperator.Less => "<",
            RelationalPatternOperator.LessOrEqual => "<=",
            RelationalPatternOperator.Greater => ">",
            RelationalPatternOperator.GreaterOrEqual => ">=",
            _ => throw ScriptFoundryException.UnsupportedOperator("relational pattern")
        };
    }

    public static string ToSourceKeyword(this PatternCombinator combinator)
    {
        return combinator switch
        {
            PatternCombinator.And => "and",
            PatternCombinator.Or => "or",
            _ => throw ScriptFoundryException.UnsupportedOperator("pattern combinator")
        };
    }

    public static RelationalPatternOperator ToRelationalPatternOperator(this BinaryOperatorKind kind)
    {
        return kind switch
        {
            BinaryOperatorKind.LessThan => RelationalPatternOperator.Less,
            BinaryOperatorKind.LessThanOrEqual => RelationalPatternOperator.LessOrEqual,
            BinaryOperatorKind.GreaterThan => RelationalPatternOperator.Greater,
            BinaryOperatorKind.GreaterThanOrEqual => RelationalPatternOperator.GreaterOrEqual,
            _ => throw ScriptFoundryException.UnsupportedOperator("relational pattern")
        };
    }

    public static PatternCombinator ToPatternCombinator(this BinaryOperatorKind kind)
    {
        return kind switch
        {
            BinaryOperatorKind.And => PatternCombinator.And,
            BinaryOperatorKind.Or => PatternCombinator.Or,
            _ => throw ScriptFoundryException.UnsupportedOperator("pattern combinator")
        };
    }

    public static AssignmentOperator ToAssignmentOperator(this SyntaxKind kind)
    {
        return kind switch
        {
            SyntaxKind.SimpleAssignmentExpression => AssignmentOperator.Assign,
            SyntaxKind.AddAssignmentExpression => AssignmentOperator.Add,
            SyntaxKind.SubtractAssignmentExpression => AssignmentOperator.Subtract,
            SyntaxKind.MultiplyAssignmentExpression => AssignmentOperator.Multiply,
            SyntaxKind.DivideAssignmentExpression => AssignmentOperator.Divide,
            SyntaxKind.ModuloAssignmentExpression => AssignmentOperator.Modulo,
            _ => throw ScriptFoundryException.UnsupportedOperator("assignment")
        };
    }

    public static BinaryOperator ToBinaryOperator(this SyntaxKind kind)
    {
        return kind switch
        {
            SyntaxKind.AddExpression => BinaryOperator.Add,
            SyntaxKind.SubtractExpression => BinaryOperator.Subtract,
            SyntaxKind.MultiplyExpression => BinaryOperator.Multiply,
            SyntaxKind.DivideExpression => BinaryOperator.Divide,
            SyntaxKind.ModuloExpression => BinaryOperator.Modulo,
            SyntaxKind.EqualsExpression => BinaryOperator.Equal,
            SyntaxKind.NotEqualsExpression => BinaryOperator.NotEqual,
            SyntaxKind.LessThanExpression => BinaryOperator.Less,
            SyntaxKind.LessThanOrEqualExpression => BinaryOperator.LessOrEqual,
            SyntaxKind.GreaterThanExpression => BinaryOperator.Greater,
            SyntaxKind.GreaterThanOrEqualExpression => BinaryOperator.GreaterOrEqual,
            SyntaxKind.LogicalAndExpression => BinaryOperator.And,
            SyntaxKind.LogicalOrExpression => BinaryOperator.Or,
            SyntaxKind.BitwiseAndExpression => BinaryOperator.BitAnd,
            SyntaxKind.BitwiseOrExpression => BinaryOperator.BitOr,
            SyntaxKind.ExclusiveOrExpression => BinaryOperator.Xor,
            SyntaxKind.LeftShiftExpression => BinaryOperator.LeftShift,
            SyntaxKind.RightShiftExpression => BinaryOperator.RightShift,
            SyntaxKind.CoalesceExpression => BinaryOperator.Coalesce,
            _ => throw ScriptFoundryException.UnsupportedOperator("binary")
        };
    }

    public static UnaryOperator ToUnaryOperator(this SyntaxKind kind)
    {
        return kind switch
        {
            SyntaxKind.UnaryPlusExpression => UnaryOperator.Plus,
            SyntaxKind.UnaryMinusExpression => UnaryOperator.Minus,
            SyntaxKind.LogicalNotExpression => UnaryOperator.Not,
            SyntaxKind.BitwiseNotExpression => UnaryOperator.BitNot,
            SyntaxKind.PreIncrementExpression => UnaryOperator.PreIncrement,
            SyntaxKind.PreDecrementExpression => UnaryOperator.PreDecrement,
            SyntaxKind.PostIncrementExpression => UnaryOperator.PostIncrement,
            SyntaxKind.PostDecrementExpression => UnaryOperator.PostDecrement,
            _ => throw ScriptFoundryException.UnsupportedOperator("unary")
        };
    }
}
